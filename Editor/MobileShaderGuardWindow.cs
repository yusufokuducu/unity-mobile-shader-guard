using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace YusufOkuducu.MobileShaderGuard.Editor
{
    /// <summary>
    /// Zero-GC Painter2D stacked horizontal severity distribution chart.
    /// </summary>
    public sealed class ShaderSeverityChartElement : VisualElement
    {
        private ShaderGuardHeatmapSummary _summary;

        public ShaderSeverityChartElement()
        {
            name = "severity-painter-chart";
            AddToClassList("severity-painter-bar");
            generateVisualContent += OnGenerateVisualContent;
        }

        public void SetSummary(ShaderGuardHeatmapSummary summary)
        {
            _summary = summary;
            MarkDirtyRepaint();
        }

        private void OnGenerateVisualContent(MeshGenerationContext ctx)
        {
            float w = contentRect.width;
            float h = contentRect.height;
            if (w < 2f || h < 2f)
                return;

            Painter2D p = ctx.painter2D;
            DrawRect(p, 0f, 0f, w, h, new Color(0.12f, 0.12f, 0.14f, 1f));

            if (_summary.totalShaders <= 0)
                return;

            float x = 0f;
            x += DrawSegment(p, x, w * _summary.criticalRatio, h, MobileShaderGuardWindow.GetSeverityColor(MobileShaderHazardSeverity.Critical));
            x += DrawSegment(p, x, w * _summary.warningRatio, h, MobileShaderGuardWindow.GetSeverityColor(MobileShaderHazardSeverity.Warning));
            x += DrawSegment(p, x, w * _summary.advisoryRatio, h, MobileShaderGuardWindow.GetSeverityColor(MobileShaderHazardSeverity.Advisory));
            DrawSegment(p, x, Mathf.Max(0f, w - x), h, MobileShaderGuardWindow.GetSeverityColor(MobileShaderHazardSeverity.Good));
        }

        private static float DrawSegment(Painter2D p, float x, float segW, float h, Color col)
        {
            if (segW <= 0.1f) return 0f;
            DrawRect(p, x, 0f, segW, h, col);
            return segW;
        }

        private static void DrawRect(Painter2D p, float x, float y, float w, float h, Color col)
        {
            p.fillColor = col;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            p.Fill();
        }
    }

    public sealed class MobileShaderGuardWindow : EditorWindow
    {
        private readonly List<ShaderSourceAuditResult> _results = new List<ShaderSourceAuditResult>();
        private readonly List<ShaderSourceAuditResult> _filteredCache = new List<ShaderSourceAuditResult>();
        private Vector2 _scroll;
        private MobileShaderHazardSeverity _minFilterSeverity = MobileShaderHazardSeverity.Good;
        private string _searchFilter = string.Empty;
        private ShaderAutoFixReport _previewFixReport;

        private VisualElement _heatmapContainer;
        private ShaderSeverityChartElement _severityChart;
        private MultiColumnListView _resultsTable;
        private Label _diffPreviewLabel;
        private Label _mcpStatusLabel;

        public IReadOnlyList<ShaderSourceAuditResult> Results => _results;
        public string SearchFilter => _searchFilter;
        public MobileShaderHazardSeverity MinimumSeverityFilter => _minFilterSeverity;
        public MultiColumnListView VirtualizedTableView => _resultsTable;
        public ShaderAutoFixReport LatestDiffPreview => _previewFixReport;

        [MenuItem("Window/Analysis/Mobile Shader Guard & HLSL Analyzer")]
        public static void ShowWindow()
        {
            var win = GetWindow<MobileShaderGuardWindow>("Mobile Shader Guard");
            win.minSize = new Vector2(780f, 560f);
            win.Show();
        }

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            if (root == null)
                return;

            root.Clear();
            ApplyThemeStyleSheet(root);
            root.AddToClassList("guard-root");
            root.AddToClassList(EditorGUIUtility.isProSkin ? "theme-dark" : "theme-light");

            var titleLabel = new Label("Mobile Shader Guard — Compiler & Stage-Aware HLSL Analyzer (v2.0)")
            {
                name = "header-title"
            };
            titleLabel.AddToClassList("header-title");
            root.Add(titleLabel);

            var infoBox = new HelpBox(
                "Audits .shader, .shadergraph, .hlsl, and .cginc assets via ShaderUtil.GetShaderData + stage-aware HLSL analysis: Fragment FP16 register pressure, Early-Z clip/discard/SV_Depth, SRP Batcher CBUFFER/#ifdef mismatches, pass-wise variant counts, and Diff-Previewed safe auto-fixes.",
                HelpBoxMessageType.Info);
            root.Add(infoBox);

            var toolbarRow = new VisualElement { name = "action-toolbar" };
            toolbarRow.AddToClassList("toolbar-row");

            var scanBtn = new Button(() =>
            {
                ScanProjectShaders();
                RefreshUiToolkitView();
            })
            {
                name = "btn-scan",
                text = "Scan Shaders & ShaderGraphs"
            };
            scanBtn.AddToClassList("toolbar-btn");

            var profileBtn = new Button(EnsureOrSelectStripProfile)
            {
                name = "btn-strip-profile",
                text = "Strip Profile Asset"
            };
            profileBtn.AddToClassList("toolbar-btn");

            var mcpBtn = new Button(() =>
            {
                MobileShaderGuardMcpLiveServer.ToggleSharedServerMenu();
                UpdateMcpStatusBadge();
            })
            {
                name = "btn-toggle-mcp",
                text = "Toggle Live MCP Server"
            };
            mcpBtn.AddToClassList("toolbar-btn");

            var exportBtn = new Button(ExportReports)
            {
                name = "btn-export",
                text = "Export MD / CSV / JSON"
            };
            exportBtn.AddToClassList("toolbar-btn-last");

            toolbarRow.Add(scanBtn);
            toolbarRow.Add(profileBtn);
            toolbarRow.Add(mcpBtn);
            toolbarRow.Add(exportBtn);
            root.Add(toolbarRow);

            _mcpStatusLabel = new Label { name = "mcp-status-label" };
            _mcpStatusLabel.AddToClassList("meta-label");
            root.Add(_mcpStatusLabel);
            UpdateMcpStatusBadge();

            var filterRow = new VisualElement { name = "filter-row" };
            filterRow.AddToClassList("toolbar-row");

            var searchField = new TextField("Search Shader / Diagnostic")
            {
                name = "search-field",
                value = _searchFilter
            };
            searchField.RegisterValueChangedCallback(evt =>
            {
                _searchFilter = evt.newValue ?? string.Empty;
                RefreshUiToolkitView();
            });
            filterRow.Add(searchField);

            AddSeverityFilterButton(filterRow, "All", MobileShaderHazardSeverity.Good);
            AddSeverityFilterButton(filterRow, "Advisory+", MobileShaderHazardSeverity.Advisory);
            AddSeverityFilterButton(filterRow, "Warning+", MobileShaderHazardSeverity.Warning);
            AddSeverityFilterButton(filterRow, "Critical", MobileShaderHazardSeverity.Critical);
            root.Add(filterRow);

            _heatmapContainer = new VisualElement { name = "heatmap-container" };
            root.Add(_heatmapContainer);

            _resultsTable = BuildVirtualizedShaderTable();
            root.Add(_resultsTable);

            var diffActionRow = new VisualElement { name = "diff-action-row" };
            diffActionRow.AddToClassList("toolbar-row");
            var applyDiffBtn = new Button(() => ApplyPreviewedFixToDisk())
            {
                name = "btn-apply-diff",
                text = "Apply Previewed Safe Auto-Fix to File"
            };
            applyDiffBtn.AddToClassList("toolbar-btn-last");
            diffActionRow.Add(applyDiffBtn);
            root.Add(diffActionRow);

            var diffBox = new ScrollView { name = "diff-preview-scroll" };
            diffBox.AddToClassList("diff-preview-box");
            _diffPreviewLabel = new Label("Select a .shader/.hlsl row and click 'Preview Diff' to inspect safe auto-fix changes before saving.")
            {
                name = "diff-preview-label"
            };
            _diffPreviewLabel.AddToClassList("meta-label");
            diffBox.Add(_diffPreviewLabel);
            root.Add(diffBox);

            RefreshUiToolkitView();
        }

        private MultiColumnListView BuildVirtualizedShaderTable()
        {
            var table = new MultiColumnListView
            {
                name = "shader-results-table",
                fixedItemHeight = 26f,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                selectionType = SelectionType.Single,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly
            };
            table.AddToClassList("virtualized-table");

            AddColumn(table, "severity", "Severity", 78f, false, i => _filteredCache[i].severity.ToString());
            AddColumn(table, "shader", "Shader / Path", 210f, true, i => $"{_filteredCache[i].shaderName} ({_filteredCache[i].assetPath})");
            AddColumn(table, "score", "Score", 62f, false, i => $"{_filteredCache[i].mobileReadinessScore}/100");
            AddColumn(table, "fp16", "Frag FP16", 76f, false, i => $"{(_filteredCache[i].fragmentFp16Ratio * 100f):F0}%");
            AddColumn(table, "variants", "Pass Variants", 95f, false, i => $"{_filteredCache[i].estimatedKeywordBurstRiskScore}x ({Math.Max(1, _filteredCache[i].passCount)}P)");
            AddColumn(table, "cbuffer", "SRP CBuffer", 96f, false, i =>
                _filteredCache[i].hasMismatchedSrpBatcherCBuffer ? "MISMATCH"
                : (_filteredCache[i].hasConditionalPreprocessorInCBuffer ? "CONDITIONAL"
                : (_filteredCache[i].hasSrpBatcherCBuffer ? "OK" : "Missing")));

            var actionCol = new Column
            {
                name = "actions",
                title = "Diff / Fix",
                width = 96f,
                minWidth = 80f,
                stretchable = false,
                makeCell = () =>
                {
                    var btn = new Button { text = "Preview Diff" };
                    btn.clicked += () =>
                    {
                        if (btn.userData is string targetPath && !string.IsNullOrEmpty(targetPath))
                            PreviewShaderDiffFromFile(targetPath);
                    };
                    return btn;
                },
                bindCell = (el, index) =>
                {
                    if (el is Button btn)
                    {
                        btn.userData = (index >= 0 && index < _filteredCache.Count) ? _filteredCache[index].assetPath : null;
                    }
                }
            };
            table.columns.Add(actionCol);

            table.itemsSource = _filteredCache;
            return table;
        }

        private static void AddColumn(
            MultiColumnListView table,
            string colName,
            string title,
            float width,
            bool stretchable,
            Func<int, string> selector)
        {
            table.columns.Add(new Column
            {
                name = colName,
                title = title,
                width = width,
                minWidth = 50f,
                stretchable = stretchable,
                makeCell = () =>
                {
                    var l = new Label();
                    l.AddToClassList("cell-label");
                    return l;
                },
                bindCell = (el, idx) =>
                {
                    if (el is Label l && idx >= 0 && table.itemsSource != null && idx < table.itemsSource.Count)
                        l.text = selector(idx) ?? string.Empty;
                }
            });
        }

        public bool ApplyPreviewedFixToDisk()
        {
            if (_previewFixReport == null || !_previewFixReport.modified ||
                string.IsNullOrEmpty(_previewFixReport.assetPath) || !File.Exists(_previewFixReport.assetPath))
            {
                return false;
            }

            File.WriteAllText(_previewFixReport.assetPath, _previewFixReport.patchedSource, Encoding.UTF8);
            AssetDatabase.ImportAsset(_previewFixReport.assetPath);
            ScanProjectShaders();
            RefreshUiToolkitView();
            return true;
        }

        public ShaderAutoFixReport PreviewShaderDiff(string rawSource, string assetPath = "<Memory>")
        {
            _previewFixReport = MobileShaderGuardMcpBridge.AutoFixShaderSource(rawSource, assetPath);
            if (_diffPreviewLabel != null)
            {
                _diffPreviewLabel.text = _previewFixReport.modified
                    ? _previewFixReport.unifiedDiff
                    : $"No auto-fixable HLSL changes required for {assetPath}.";
            }
            return _previewFixReport;
        }

        private void PreviewShaderDiffFromFile(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath))
                return;
            PreviewShaderDiff(File.ReadAllText(assetPath), assetPath);
        }

        private void UpdateMcpStatusBadge()
        {
            if (_mcpStatusLabel == null) return;
            MobileShaderGuardMcpLiveServer srv = MobileShaderGuardMcpLiveServer.Shared;
            _mcpStatusLabel.text = srv.IsRunning
                ? $"Live Loopback MCP Server: ONLINE at {srv.EndpointUrl}"
                : "Live Loopback MCP Server: Stopped (Click 'Toggle Live MCP Server' or use `unity mcp`)";
        }

        private static void ApplyThemeStyleSheet(VisualElement root)
        {
            string[] guids = AssetDatabase.FindAssets("ShaderGuardTheme t:StyleSheet");
            if (guids != null && guids.Length > 0)
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(guids[0]));
                if (sheet != null)
                    root.styleSheets.Add(sheet);
            }
        }

        private void AddSeverityFilterButton(VisualElement parent, string label, MobileShaderHazardSeverity sev)
        {
            var btn = new Button(() =>
            {
                _minFilterSeverity = sev;
                RefreshUiToolkitView();
            })
            {
                name = $"btn-filter-{sev}",
                text = label
            };
            btn.AddToClassList("filter-btn");
            parent.Add(btn);
        }

        public void SetAuditResults(IEnumerable<ShaderSourceAuditResult> customResults)
        {
            _results.Clear();
            if (customResults != null)
                _results.AddRange(customResults);
            RefreshUiToolkitView();
        }

        public void SetSearchFilter(string query)
        {
            _searchFilter = query ?? string.Empty;
            RefreshUiToolkitView();
        }

        public void SetMinimumSeverityFilter(MobileShaderHazardSeverity severity)
        {
            _minFilterSeverity = severity;
            RefreshUiToolkitView();
        }

        public List<ShaderSourceAuditResult> GetFilteredResults()
        {
            var filtered = new List<ShaderSourceAuditResult>(_results.Count);
            string q = (_searchFilter ?? string.Empty).Trim();

            for (int i = 0; i < _results.Count; i++)
            {
                ShaderSourceAuditResult r = _results[i];
                if (r == null || r.severity < _minFilterSeverity)
                    continue;

                if (!string.IsNullOrEmpty(q))
                {
                    bool match =
                        (!string.IsNullOrEmpty(r.shaderName) && r.shaderName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (!string.IsNullOrEmpty(r.assetPath) && r.assetPath.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);

                    if (!match && r.diagnostics != null)
                    {
                        for (int d = 0; d < r.diagnostics.Count; d++)
                        {
                            if (r.diagnostics[d] != null && r.diagnostics[d].IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                match = true;
                                break;
                            }
                        }
                    }

                    if (!match)
                        continue;
                }

                filtered.Add(r);
            }

            return filtered;
        }

        public void RefreshUiToolkitView()
        {
            if (_heatmapContainer == null)
                return;

            _heatmapContainer.Clear();
            ShaderGuardHeatmapSummary heatmap = MobileShaderGuardMcpBridge.ComputeHeatmapSummary(_results);
            _heatmapContainer.Add(BuildHeatmapVisualElement(heatmap, out _severityChart));

            _filteredCache.Clear();
            _filteredCache.AddRange(GetFilteredResults());
            if (_resultsTable != null)
            {
                _resultsTable.itemsSource = _filteredCache;
                _resultsTable.Rebuild();
            }
        }

        public static VisualElement BuildHeatmapVisualElement(ShaderGuardHeatmapSummary h, out ShaderSeverityChartElement chart)
        {
            var box = new VisualElement { name = "heatmap-summary-card" };
            box.AddToClassList("summary-card");

            var statsLabel = new Label(
                $"Severity Heatmap — Audited: {h.totalShaders} | Critical: {h.criticalCount} | Warning: {h.warningCount} | " +
                $"Advisory: {h.advisoryCount} | Good: {h.goodCount} | Avg Readiness: {h.averageReadinessScore:F1}/100 | Avg Frag FP16: {(h.averageFp16Ratio * 100f):F0}%")
            {
                name = "heatmap-stats-label"
            };
            box.Add(statsLabel);

            chart = new ShaderSeverityChartElement();
            chart.SetSummary(h);
            box.Add(chart);

            var readinessBar = new ProgressBar
            {
                name = "overall-readiness-gauge",
                lowValue = 0f,
                highValue = 100f,
                value = h.averageReadinessScore,
                title = $"Project Mobile TBDR Readiness: {h.averageReadinessScore:F1} / 100 (Clip/Discard: {h.totalClipDiscardCount} | In-Loop Tex: {h.totalInLoopTexSampleCount} | CBUFFER Hazards: {h.mismatchedCBufferCount})"
            };
            box.Add(readinessBar);

            return box;
        }

        public static Color GetSeverityColor(MobileShaderHazardSeverity severity)
        {
            switch (severity)
            {
                case MobileShaderHazardSeverity.Critical:
                    return new Color(0.88f, 0.24f, 0.24f, 1f);
                case MobileShaderHazardSeverity.Warning:
                    return new Color(0.92f, 0.62f, 0.16f, 1f);
                case MobileShaderHazardSeverity.Advisory:
                    return new Color(0.28f, 0.64f, 0.92f, 1f);
                default:
                    return new Color(0.24f, 0.76f, 0.42f, 1f);
            }
        }

        private void OnGUI()
        {
            if (rootVisualElement != null && rootVisualElement.childCount > 0)
                return;

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Mobile Shader Guard — Static HLSL Analyzer & Variant Stripper", EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var r in GetFilteredResults())
            {
                EditorGUILayout.LabelField($"[{r.severity}] {r.shaderName} ({r.mobileReadinessScore}/100)");
            }
            EditorGUILayout.EndScrollView();
        }

        private void ScanProjectShaders()
        {
            _results.Clear();
            _results.AddRange(MobileShaderGuardCli.ScanDirectoryShaders("Assets"));
        }

        private void ExportReports()
        {
            if (_results.Count == 0)
                ScanProjectShaders();

            string path = EditorUtility.SaveFilePanel("Export Mobile Shader Guard Report", "", "MobileShaderGuardAudit.md", "md");
            if (string.IsNullOrEmpty(path))
                return;

            File.WriteAllText(path, MobileHlslStaticAnalyzer.ExportAuditResultsToMarkdown(_results), Encoding.UTF8);
            string csvPath = Path.ChangeExtension(path, ".csv");
            File.WriteAllText(csvPath, MobileHlslStaticAnalyzer.ExportAuditResultsToCsv(_results), Encoding.UTF8);
            string jsonPath = Path.ChangeExtension(path, ".json");
            File.WriteAllText(jsonPath, MobileShaderGuardMcpBridge.ExportAuditReportToJson(_results), Encoding.UTF8);
            EditorUtility.RevealInFinder(path);
        }

        private static void EnsureOrSelectStripProfile()
        {
            string[] guids = AssetDatabase.FindAssets("t:MobileShaderStripProfile");
            if (guids != null && guids.Length > 0)
            {
                string existingPath = AssetDatabase.GUIDToAssetPath(guids[0]);
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<MobileShaderStripProfile>(existingPath);
                EditorGUIUtility.PingObject(Selection.activeObject);
                return;
            }

            var profile = CreateInstance<MobileShaderStripProfile>();
            const string targetPath = "Assets/MobileShaderStripProfile.asset";
            AssetDatabase.CreateAsset(profile, targetPath);
            AssetDatabase.SaveAssets();
            Selection.activeObject = profile;
            EditorGUIUtility.PingObject(profile);
        }
    }
}
