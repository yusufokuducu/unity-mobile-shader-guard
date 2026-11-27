using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace YusufOkuducu.MobileShaderGuard.Editor
{
    [Serializable]
    public struct MaliocCycleMetrics
    {
        public bool executed;
        public string targetGpuCore;
        public int workRegisters;
        public int uniformRegisters;
        public bool hasStackSpilling;
        public int stackSpillBytes;
        public float fmaCycles;
        public float cvtCycles;
        public float sfuCycles;
        public float loadStoreCycles;
        public float textureCycles;
        public string boundPipeline;
        public string rawDiagnosticSummary;
    }

    /// <summary>
    /// Integrates Unity's native ShaderUtil.GetShaderData compiler backend (expanding all #include chains
    /// and .shadergraph assets, and verifying compiled UnityPerMaterial ConstantBuffer byte layouts across passes),
    /// unified Before/After diff generation, and optional ARM Mali Offline Compiler (malioc) cycle analysis.
    /// </summary>
    public static class MobileShaderCompilerAnalyzer
    {
        public delegate (int exitCode, string stdout, string stderr) ExternalProcessRunner(string fileName, string arguments);

        private static ExternalProcessRunner _customProcessRunnerForTests;

        public static void SetProcessRunnerForTesting(ExternalProcessRunner runner)
        {
            _customProcessRunnerForTests = runner;
        }

        /// <summary>
        /// Uses UnityEditor.ShaderUtil.GetShaderData to preprocess and compile a Shader or ShaderGraph asset
        /// for Android Vulkan, resolving all #include files and verifying cross-pass UnityPerMaterial byte sizes.
        /// </summary>
        public static ShaderSourceAuditResult AuditCompiledShaderAsset(Shader shader, string assetPath = null)
        {
            string resolvedPath = !string.IsNullOrEmpty(assetPath)
                ? assetPath
                : (shader != null ? AssetDatabase.GetAssetPath(shader) : "<NullShader>");

            if (shader == null)
            {
                return new ShaderSourceAuditResult
                {
                    assetPath = resolvedPath,
                    shaderName = "<Null>",
                    severity = MobileShaderHazardSeverity.Warning,
                    mobileReadinessScore = 0,
                    diagnostics = new List<string> { $"Shader asset not found or failed to load at '{resolvedPath}'." }
                };
            }

            ShaderData data = ShaderUtil.GetShaderData(shader);
            if (data == null || data.SubshaderCount == 0)
            {
                return MobileHlslStaticAnalyzer.AnalyzeShaderFile(resolvedPath);
            }

            int subIdx = SelectBestSubshaderIndex(data);
            ShaderData.Subshader subshader = data.GetSubshader(subIdx);
            int passCount = subshader != null ? subshader.PassCount : 0;

            var expandedPassSource = new StringBuilder(8192);
            int firstPerMaterialSize = -1;
            bool hasPerMaterialCBuffer = false;
            bool hasPerMaterialMismatch = false;
            int cbufferPassCount = 0;
            long summedPassVariants = 0;

            for (int p = 0; p < passCount; p++)
            {
                ShaderData.Pass pass = subshader.GetPass(p);
                if (pass == null || pass.IsGrabPass)
                    continue;

                var passId = new PassIdentifier((uint)subIdx, (uint)p);
                LocalKeyword[] passKeywords = ShaderUtil.GetPassKeywords(shader, passId);
                int userPassKwCount = CountNonBuiltInPassKeywords(passKeywords);
                // Conservative user-keyword variant estimate bounded per pass (excluding built-in mutually-exclusive stereo/engine keywords)
                long estPassPerms = userPassKwCount > 0 ? (1L << Math.Min(16, userPassKwCount)) : 1L;
                summedPassVariants = Math.Min(1048576L, summedPassVariants + estPassPerms);

                // Prefer pass.SourceCode (author HLSL & ShaderGraph-generated HLSL without 600KB of dead Core.hlsl library code),
                // expanding project-local #include files, and falling back to Vulkan PreprocessVariant if SourceCode is empty
                // (note: on Vulkan/GLES3x, Unity stores all stages under ShaderType.Vertex).
                string passCode = pass.SourceCode;
                if (!string.IsNullOrEmpty(passCode) && !string.IsNullOrEmpty(resolvedPath))
                    passCode = MobileHlslStaticAnalyzer.ExpandProjectLocalIncludes(passCode, resolvedPath);

                if (string.IsNullOrEmpty(passCode) && (pass.HasShaderStage(ShaderType.Vertex) || pass.HasShaderStage(ShaderType.Fragment)))
                {
                    ShaderData.PreprocessedVariant pre = pass.PreprocessVariant(
                        ShaderType.Vertex,
                        Array.Empty<string>(),
                        ShaderCompilerPlatform.Vulkan,
                        BuildTarget.Android,
                        true);
                    if (!pre.Success || string.IsNullOrEmpty(pre.PreprocessedCode))
                    {
                        pre = pass.PreprocessVariant(
                            ShaderType.Fragment,
                            Array.Empty<string>(),
                            ShaderCompilerPlatform.Vulkan,
                            BuildTarget.Android,
                            true);
                    }
                    if (pre.Success && !string.IsNullOrEmpty(pre.PreprocessedCode))
                        passCode = pre.PreprocessedCode;
                }

                if (!string.IsNullOrEmpty(passCode))
                {
                    bool hasProgramFence = passCode.IndexOf("HLSLPROGRAM", StringComparison.Ordinal) >= 0 ||
                                           passCode.IndexOf("CGPROGRAM", StringComparison.Ordinal) >= 0;
                    if (!hasProgramFence)
                        expandedPassSource.AppendLine("HLSLPROGRAM");
                    expandedPassSource.AppendLine(passCode);
                    if (!hasProgramFence)
                        expandedPassSource.AppendLine("ENDHLSL");
                }

                // Compile for Android Vulkan to inspect real compiled UnityPerMaterial ConstantBuffer byte sizes.
                // Unity packs all stages under ShaderType.Vertex for Vulkan/GLES3x; fall back to Fragment if empty.
                if (pass.HasShaderStage(ShaderType.Fragment) || pass.HasShaderStage(ShaderType.Vertex))
                {
                    ShaderData.VariantCompileInfo compiled = pass.CompileVariant(
                        ShaderType.Vertex,
                        Array.Empty<string>(),
                        ShaderCompilerPlatform.Vulkan,
                        BuildTarget.Android);

                    if (!compiled.Success || compiled.ConstantBuffers == null || compiled.ConstantBuffers.Length == 0)
                    {
                        compiled = pass.CompileVariant(
                            ShaderType.Fragment,
                            Array.Empty<string>(),
                            ShaderCompilerPlatform.Vulkan,
                            BuildTarget.Android);
                    }

                    if (compiled.Success && compiled.ConstantBuffers != null)
                    {
                        for (int c = 0; c < compiled.ConstantBuffers.Length; c++)
                        {
                            ShaderData.ConstantBufferInfo cb = compiled.ConstantBuffers[c];
                            if (string.Equals(cb.Name, "UnityPerMaterial", StringComparison.Ordinal))
                            {
                                hasPerMaterialCBuffer = true;
                                cbufferPassCount++;
                                if (firstPerMaterialSize < 0)
                                    firstPerMaterialSize = cb.Size;
                                else if (cb.Size != firstPerMaterialSize)
                                    hasPerMaterialMismatch = true;
                            }
                        }
                    }
                }
            }

            ShaderSourceAuditResult result = expandedPassSource.Length > 0
                ? MobileHlslStaticAnalyzer.AnalyzeShaderSource(expandedPassSource.ToString(), resolvedPath)
                : MobileHlslStaticAnalyzer.AnalyzeShaderFile(resolvedPath);

            result.shaderName = shader.name;
            result.passCount = Math.Max(1, passCount);
            if (hasPerMaterialCBuffer)
            {
                result.hasSrpBatcherCBuffer = true;
                result.cbufferPassCount = cbufferPassCount;
                result.compiledUnityPerMaterialBytes = Math.Max(0, firstPerMaterialSize);
                if (hasPerMaterialMismatch)
                    result.hasMismatchedSrpBatcherCBuffer = true;
            }

            if (summedPassVariants > result.estimatedKeywordBurstRiskScore &&
                (result.multiCompileDirectiveCount == 0 && result.shaderFeatureDirectiveCount == 0 || summedPassVariants > 2))
            {
                result.estimatedKeywordBurstRiskScore = (int)summedPassVariants;
            }

            MobileHlslStaticAnalyzer.EvaluateDiagnostics(result);
            return result;
        }

        private static readonly string[] BuiltInEnginePassKeywordPrefixes =
        {
            "STEREO_",
            "UNITY_SINGLE_PASS_STEREO",
            "INSTANCING_ON",
            "PROCEDURAL_INSTANCING_ON",
            "DOTS_INSTANCING_ON",
            "EDITOR_VISUALIZATION",
            "DEBUG_DISPLAY",
            "FOG_",
            "LIGHTMAP_",
            "DIRLIGHTMAP_",
            "DYNAMICLIGHTMAP_",
            "LIGHTPROBE_SH",
            "SHADOWS_SHADOWMASK",
            "LOD_FADE_CROSSFADE",
            "_WRITE_RENDERING_LAYERS",
            "PROBE_VOLUMES_"
        };

        private static int CountNonBuiltInPassKeywords(LocalKeyword[] keywords)
        {
            if (keywords == null || keywords.Length == 0)
                return 0;

            int count = 0;
            for (int i = 0; i < keywords.Length; i++)
            {
                string name = keywords[i].name;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                bool isEngine = false;
                for (int p = 0; p < BuiltInEnginePassKeywordPrefixes.Length; p++)
                {
                    if (name.StartsWith(BuiltInEnginePassKeywordPrefixes[p], StringComparison.Ordinal))
                    {
                        isEngine = true;
                        break;
                    }
                }
                if (!isEngine)
                    count++;
            }
            return count;
        }

        private static int SelectBestSubshaderIndex(ShaderData data)
        {
            int activeIdx = Mathf.Clamp(data.ActiveSubshaderIndex, 0, data.SubshaderCount - 1);
            ShaderData.Subshader activeSub = data.GetSubshader(activeIdx);
            int bestIdx = activeIdx;
            int bestPasses = activeSub != null ? activeSub.PassCount : 0;

            // In batchmode/NullGfxDevice, Unity activates the 1-pass fallback subshader (e.g. Sub[2] on URP/Lit).
            // Prefer the primary multi-pass subshader so headless CI audits the real SRP shader passes.
            if (bestPasses <= 1 && data.SubshaderCount > 1)
            {
                for (int i = 0; i < data.SubshaderCount; i++)
                {
                    ShaderData.Subshader sub = data.GetSubshader(i);
                    int pCount = sub != null ? sub.PassCount : 0;
                    if (pCount > bestPasses)
                    {
                        bestPasses = pCount;
                        bestIdx = i;
                    }
                }
            }

            return bestIdx;
        }

        /// <summary>
        /// Generates a standard unified diff (Before vs After) for safe review prior to writing HLSL changes to disk.
        /// </summary>
        public static string GenerateUnifiedDiff(string beforeSource, string afterSource, string assetPath = "Shader.shader")
        {
            string left = (beforeSource ?? string.Empty).Replace("\r\n", "\n");
            string right = (afterSource ?? string.Empty).Replace("\r\n", "\n");
            if (string.Equals(left, right, StringComparison.Ordinal))
                return string.Empty;

            string[] oldLines = left.Split('\n');
            string[] newLines = right.Split('\n');

            var sb = new StringBuilder(Math.Max(256, (left.Length + right.Length) / 2));
            string cleanPath = string.IsNullOrEmpty(assetPath) ? "Shader.shader" : assetPath.Replace('\\', '/');
            sb.Append("--- a/").AppendLine(cleanPath);
            sb.Append("+++ b/").AppendLine(cleanPath);
            sb.AppendFormat(CultureInfo.InvariantCulture, "@@ -1,{0} +1,{1} @@", oldLines.Length, newLines.Length).AppendLine();

            int i = 0;
            int j = 0;
            while (i < oldLines.Length || j < newLines.Length)
            {
                if (i < oldLines.Length && j < newLines.Length &&
                    string.Equals(oldLines[i], newLines[j], StringComparison.Ordinal))
                {
                    sb.Append(' ').AppendLine(oldLines[i]);
                    i++;
                    j++;
                    continue;
                }

                // Lookahead window of 6 lines to resynchronize unchanged context cleanly
                int syncOld = -1;
                int syncNew = -1;
                for (int look = 1; look <= 6 && syncOld < 0; look++)
                {
                    for (int o = i; o <= Math.Min(oldLines.Length - 1, i + look); o++)
                    {
                        for (int n = j; n <= Math.Min(newLines.Length - 1, j + look); n++)
                        {
                            if (string.Equals(oldLines[o], newLines[n], StringComparison.Ordinal))
                            {
                                syncOld = o;
                                syncNew = n;
                                break;
                            }
                        }
                        if (syncOld >= 0) break;
                    }
                }

                if (syncOld >= 0)
                {
                    while (i < syncOld)
                        sb.Append('-').AppendLine(oldLines[i++]);
                    while (j < syncNew)
                        sb.Append('+').AppendLine(newLines[j++]);
                }
                else
                {
                    if (i < oldLines.Length)
                        sb.Append('-').AppendLine(oldLines[i++]);
                    if (j < newLines.Length)
                        sb.Append('+').AppendLine(newLines[j++]);
                }
            }

            return sb.ToString();
        }

        public static bool IsMaliocAvailable(string customMaliocPath = null)
        {
            if (_customProcessRunnerForTests != null)
                return true;

            string exe = string.IsNullOrWhiteSpace(customMaliocPath) ? "malioc" : customMaliocPath.Trim();
            try
            {
                (int code, string stdout, _) = RunDefaultProcess(exe, "--version");
                return code == 0 && !string.IsNullOrEmpty(stdout);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Runs ARM Mali Offline Compiler (malioc --format json) on an ESSL/SPIR-V fragment shader file
        /// and extracts hardware register usage, stack spilling, and FMA/CVT/SFU/LS/T pipeline cycle counts.
        /// </summary>
        public static MaliocCycleMetrics RunMaliocFragmentAudit(
            string shaderFilePath,
            string targetGpuCore = "Mali-G715",
            string customMaliocPath = null)
        {
            string exe = string.IsNullOrWhiteSpace(customMaliocPath) ? "malioc" : customMaliocPath.Trim();
            string core = string.IsNullOrWhiteSpace(targetGpuCore) ? "Mali-G715" : targetGpuCore.Trim();

            if (string.IsNullOrWhiteSpace(shaderFilePath))
            {
                return new MaliocCycleMetrics
                {
                    executed = false,
                    targetGpuCore = core,
                    rawDiagnosticSummary = "Missing shader file path."
                };
            }

            ExternalProcessRunner runner = _customProcessRunnerForTests ?? RunDefaultProcess;
            try
            {
                string args = $"--format json --core {core} --fragment \"{shaderFilePath}\"";
                (int exitCode, string stdout, string stderr) = runner(exe, args);
                if (exitCode != 0 || string.IsNullOrWhiteSpace(stdout))
                {
                    return new MaliocCycleMetrics
                    {
                        executed = false,
                        targetGpuCore = core,
                        rawDiagnosticSummary = string.IsNullOrWhiteSpace(stderr)
                            ? "malioc not found on PATH or returned empty output."
                            : stderr.Trim()
                    };
                }

                return ParseMaliocJsonOutput(stdout, core);
            }
            catch (Exception ex)
            {
                return new MaliocCycleMetrics
                {
                    executed = false,
                    targetGpuCore = core,
                    rawDiagnosticSummary = $"malioc unavailable: {ex.Message}"
                };
            }
        }

        public static MaliocCycleMetrics ParseMaliocJsonOutput(string maliocJson, string defaultCore = "Mali-G715")
        {
            var m = new MaliocCycleMetrics
            {
                executed = !string.IsNullOrWhiteSpace(maliocJson),
                targetGpuCore = defaultCore
            };
            if (!m.executed)
                return m;

            m.workRegisters = MatchIntProperty(maliocJson, "num_work_registers");
            m.uniformRegisters = MatchIntProperty(maliocJson, "num_uniform_registers");
            m.stackSpillBytes = MatchIntProperty(maliocJson, "num_stack_spilling_bytes");
            bool explicitSpillBool = Regex.IsMatch(maliocJson, @"""has_stack_spilling""\s*:\s*true", RegexOptions.IgnoreCase);
            m.hasStackSpilling = explicitSpillBool || m.stackSpillBytes > 0;

            m.fmaCycles = MatchFloatProperty(maliocJson, "fma");
            m.cvtCycles = MatchFloatProperty(maliocJson, "cvt");
            m.sfuCycles = MatchFloatProperty(maliocJson, "sfu");
            m.loadStoreCycles = MatchFloatProperty(maliocJson, "load_store");
            m.textureCycles = MatchFloatProperty(maliocJson, "texture");

            Match boundMatch = Regex.Match(maliocJson, @"""bound_pipelines""\s*:\s*\[\s*""([^""]+)""");
            m.boundPipeline = boundMatch.Success ? boundMatch.Groups[1].Value : "arith_total";

            m.rawDiagnosticSummary =
                $"{m.targetGpuCore}: WorkRegs={m.workRegisters}, StackSpill={m.hasStackSpilling} ({m.stackSpillBytes}B), " +
                $"FMA={m.fmaCycles:F2}c, LS={m.loadStoreCycles:F2}c, Tex={m.textureCycles:F2}c, Bound={m.boundPipeline}";
            return m;
        }

        private static int MatchIntProperty(string json, string prop)
        {
            Match m = Regex.Match(json, $@"""{Regex.Escape(prop)}""\s*:\s*(\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        }

        private static float MatchFloatProperty(string json, string prop)
        {
            Match m = Regex.Match(json, $@"""{Regex.Escape(prop)}""\s*:\s*([0-9]+(?:\.[0-9]+)?)");
            return m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
        }

        private static (int exitCode, string stdout, string stderr) RunDefaultProcess(string exe, string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var proc = Process.Start(psi))
            {
                if (proc == null)
                    return (-1, string.Empty, "Failed to start process.");
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(10000);
                return (proc.ExitCode, stdout, stderr);
            }
        }
    }
}
