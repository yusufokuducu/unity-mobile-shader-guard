using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace YusufOkuducu.MobileShaderGuard.Editor
{
    public static class MobileShaderGuardCli
    {
        public static List<ShaderSourceAuditResult> ScanDirectoryShaders(string rootDirectory = "Assets")
        {
            var results = new List<ShaderSourceAuditResult>();
            if (string.IsNullOrEmpty(rootDirectory) || !Directory.Exists(rootDirectory))
                return results;

            string[] files = Directory.GetFiles(rootDirectory, "*.*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string ext = Path.GetExtension(files[i]);
                bool isSourceShader =
                    string.Equals(ext, ".shader", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".hlsl", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".cginc", StringComparison.OrdinalIgnoreCase);
                bool isShaderGraph =
                    string.Equals(ext, ".shadergraph", StringComparison.OrdinalIgnoreCase);

                if (!isSourceShader && !isShaderGraph)
                    continue;

                string normalized = files[i].Replace('\\', '/');
                if (isShaderGraph || string.Equals(ext, ".shader", StringComparison.OrdinalIgnoreCase))
                {
                    Shader loadedShader = AssetDatabase.LoadAssetAtPath<Shader>(normalized);
                    if (loadedShader != null)
                    {
                        results.Add(MobileShaderCompilerAnalyzer.AuditCompiledShaderAsset(loadedShader, normalized));
                        continue;
                    }
                }

                if (isSourceShader)
                {
                    results.Add(MobileHlslStaticAnalyzer.AnalyzeShaderFile(normalized));
                }
            }

            results.Sort((a, b) =>
            {
                int sevCmp = b.severity.CompareTo(a.severity);
                if (sevCmp != 0) return sevCmp;
                return a.mobileReadinessScore.CompareTo(b.mobileReadinessScore);
            });

            return results;
        }

        /// <summary>
        /// Batchmode / CI entrypoint:
        /// unity -batchmode -quit -projectPath . -executeMethod YusufOkuducu.MobileShaderGuard.Editor.MobileShaderGuardCli.RunCiAudit -failOnCritical
        /// </summary>
        public static void RunCiAudit()
        {
            string[] args = Environment.GetCommandLineArgs();
            ParseCliOptions(args, out bool failOnCritical, out string rootDir);

            List<ShaderSourceAuditResult> results = ScanDirectoryShaders(rootDir);
            string logDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
            if (!Directory.Exists(logDir))
                Directory.CreateDirectory(logDir);

            string csvPath = Path.Combine(logDir, "MobileShaderGuardAudit.csv");
            string mdPath = Path.Combine(logDir, "MobileShaderGuardAudit.md");
            string jsonPath = Path.Combine(logDir, "MobileShaderGuardMcpReport.json");

            File.WriteAllText(csvPath, MobileHlslStaticAnalyzer.ExportAuditResultsToCsv(results), Encoding.UTF8);
            File.WriteAllText(mdPath, MobileHlslStaticAnalyzer.ExportAuditResultsToMarkdown(results), Encoding.UTF8);
            File.WriteAllText(jsonPath, MobileShaderGuardMcpBridge.ExportAuditReportToJson(results), Encoding.UTF8);

            bool passedGate = EvaluateCiQualityGate(results, out int criticalCount, out string failureReason);
            Debug.Log($"[MobileShaderGuard CI] Audited {results.Count} shader files ({criticalCount} Critical). GatePassed={passedGate}. Reports saved to {logDir}");

            if (failOnCritical && !passedGate)
            {
                Debug.LogError($"[MobileShaderGuard CI] Quality gate failed: {failureReason}");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        public static bool EvaluateCiQualityGate(
            IReadOnlyList<ShaderSourceAuditResult> results,
            out int criticalCount,
            out string failureReason)
        {
            criticalCount = 0;
            failureReason = string.Empty;
            if (results == null) return true;

            for (int i = 0; i < results.Count; i++)
            {
                if (results[i] != null && results[i].severity == MobileShaderHazardSeverity.Critical)
                    criticalCount++;
            }

            if (criticalCount > 0)
            {
                failureReason = $"Detected {criticalCount} Critical mobile shader hazard(s).";
                return false;
            }
            return true;
        }

        public static void ParseCliOptions(string[] args, out bool failOnCritical, out string rootDir)
        {
            failOnCritical = false;
            rootDir = "Assets";
            if (args == null) return;

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-failOnCritical", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "--fail-on-critical", StringComparison.OrdinalIgnoreCase))
                {
                    failOnCritical = true;
                }
                else if (string.Equals(args[i], "-shaderRoot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    rootDir = MobileShaderGuardMcpBridge.SanitizeProjectRelativePath(args[++i]);
                }
            }
        }

        public static string RunMcpAuditJson()
        {
            return RunMcpAuditJson("Assets");
        }

        public static string RunMcpAuditJson(string rootDirectory)
        {
            string safeDir = MobileShaderGuardMcpBridge.SanitizeProjectRelativePath(string.IsNullOrEmpty(rootDirectory) ? "Assets" : rootDirectory);
            List<ShaderSourceAuditResult> results = ScanDirectoryShaders(safeDir);
            string json = MobileShaderGuardMcpBridge.ExportAuditReportToJson(results);

            string logDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
            if (!Directory.Exists(logDir))
                Directory.CreateDirectory(logDir);

            string jsonPath = Path.Combine(logDir, "MobileShaderGuardMcpReport.json");
            File.WriteAllText(jsonPath, json, Encoding.UTF8);
            Debug.Log($"[MobileShaderGuard MCP] Exported structured JSON audit ({results.Count} shaders) to {jsonPath}");
            return json;
        }
    }
}
