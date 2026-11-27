#if YUSUF_UNITY_PIPELINE_CLI
using System;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

namespace YusufOkuducu.MobileShaderGuard.Editor.PipelineCli
{
    public static class MobileShaderGuardPipelineCommands
    {
        [CliCommand("shader_guard_scan", "Scan project .shader, .shadergraph, .hlsl, and .cginc files for mobile TBDR hazards", MainThreadRequired = true, Tags = new[] { "shader_guard" })]
        public static string ScanProjectShaders(
            [CliArg("folder", "Project-relative directory under Assets/ or Packages/")] string folder = "Assets")
        {
            string safeFolder = MobileShaderGuardMcpBridge.SanitizeProjectRelativePath(folder);
            return MobileShaderGuardCli.RunMcpAuditJson(safeFolder);
        }

        [CliCommand("shader_guard_compile_audit", "Compile-audit a Shader or ShaderGraph asset via ShaderUtil.GetShaderData", MainThreadRequired = true, Tags = new[] { "shader_guard" })]
        public static string CompileAuditAsset(
            [CliArg("assetPath", "Asset path to .shader or .shadergraph", Required = true)] string assetPath)
        {
            string safePath = MobileShaderGuardMcpBridge.SanitizeProjectRelativePath(assetPath);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(safePath);
            ShaderSourceAuditResult audit = MobileShaderCompilerAnalyzer.AuditCompiledShaderAsset(shader, safePath);
            return MobileShaderGuardMcpBridge.ExportAuditReportToJson(new[] { audit });
        }

        [CliCommand("shader_guard_preview_autofix", "Generate a safe Before/After unified diff for mobile HLSL auto-fixes without mutating global URP keywords", MainThreadRequired = true, Tags = new[] { "shader_guard" })]
        public static string PreviewAutoFix(
            [CliArg("assetPath", "Asset path to .shader or .hlsl", Required = true)] string assetPath)
        {
            string safePath = MobileShaderGuardMcpBridge.SanitizeProjectRelativePath(assetPath);
            if (!System.IO.File.Exists(safePath))
                throw new System.IO.FileNotFoundException($"Shader file not found at '{safePath}'.", safePath);

            if (safePath.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase))
            {
                var sgShader = AssetDatabase.LoadAssetAtPath<Shader>(safePath);
                ShaderSourceAuditResult compiledAudit = MobileShaderCompilerAnalyzer.AuditCompiledShaderAsset(sgShader, safePath);
                compiledAudit.diagnostics.Add("AUTO-FIX SKIPPED: .shadergraph files are Shader Graph JSON assets and cannot be patched as raw HLSL text; apply precision/keyword changes inside Shader Graph.");
                var sgReport = new ShaderAutoFixReport
                {
                    assetPath = safePath,
                    modified = false,
                    scoreBefore = compiledAudit.mobileReadinessScore,
                    scoreAfter = compiledAudit.mobileReadinessScore,
                    severityBefore = compiledAudit.severity,
                    severityAfter = compiledAudit.severity,
                    patchedSource = string.Empty,
                    unifiedDiff = string.Empty,
                    beforeAudit = compiledAudit,
                    afterAudit = compiledAudit
                };
                return MobileShaderGuardMcpBridge.SerializeAutoFixReportJson(sgReport);
            }

            string source = System.IO.File.ReadAllText(safePath);
            ShaderAutoFixReport fix = MobileShaderGuardMcpBridge.AutoFixShaderSource(source, safePath);
            return MobileShaderGuardMcpBridge.SerializeAutoFixReportJson(fix);
        }
    }
}
#endif
