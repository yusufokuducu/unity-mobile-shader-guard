# Changelog

All notable changes to `com.yusufokuducu.mobile-shader-guard` are documented in this file.

## [2.0.0] - 2026-11-26

### Added
- **`ShaderUtil.GetShaderData` Compiler Engine (`MobileShaderCompilerAnalyzer`)**: Full `#include` and `.shadergraph` preprocessing, compiled `UnityPerMaterial` byte-size verification, unified Before/After Diff Preview (`GenerateUnifiedDiff`), and optional ARM `malioc` cycle/register-spilling runner.
- **Stage-Aware FP16 Analysis & Conditional CBUFFER Detection**: Separates vertex `float4` position math from fragment `half` register pressure (`fragmentFp16Ratio`) and flags `#if/#ifdef` branches inside `CBUFFER_START(UnityPerMaterial)`.
- **Dual-Channel Live MCP Server**: Unity 6 `[CliCommand]` bindings (`MobileShaderGuardPipelineCommands`) + loopback `127.0.0.1` HTTP server (`MobileShaderGuardMcpLiveServer`) with `Origin`/`Host`/Bearer guards and path-traversal protection.
- **Virtualized UI Toolkit & Painter2D**: `MultiColumnListView` (20,000+ rows), Light/Dark `ShaderGuardTheme.uss`, `ShaderSeverityChartElement` (`Painter2D`), `-failOnCritical` CI gate, and `Samples~/MobileShaderSamples`.

### Fixed
- Fixed Unity 6 removed API error `ShaderKeyword.GetKeywordName(Shader, ShaderKeyword)` -> `activeKeywords[i].name`.
- Prevented `AutoFixShaderSource` from converting global URP/engine keywords (`_MAIN_LIGHT_SHADOWS`, `_ADDITIONAL_LIGHTS`, `DOTS_INSTANCING_ON`, etc.) into `shader_feature_local` regardless of burst score.
- Fixed variant permutation math to multiply `#pragma multi_compile` within each pass and sum across passes instead of multiplying across passes exponentially.
- Stopped stripping `_RENDER_PASS_ENABLED` by default in `MobileShaderStripProfile` so TBDR Native RenderPass framebuffer fetch stays active.

## [1.2.0] - 2026-11-18
- Added UI Toolkit severity heatmaps, MCP JSON-RPC 2.0 auto-fix bridge, and GitHub Actions CI.

## [1.0.0] - 2026-11-18
- Initial release.
