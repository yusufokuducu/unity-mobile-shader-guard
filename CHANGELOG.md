# Changelog

All notable changes to `com.yusufokuducu.mobile-shader-guard` are documented in this file.

## [2.0.1] - 2026-11-27

### Fixed
- **Unity `6000.6.0f1` `ShaderUtil.GetShaderData` & `com.unity.pipeline` `0.8.0-exp.1` Verification**:
  - Pinned `versionDefines` to `com.unity.pipeline` `0.8.0-exp.1`, referenced `Unity.Pipeline.Attributes`, and fixed `[CliCommand]` attributes to the 2-argument signature with `Tags` (`shader_guard_scan`, `shader_guard_compile_audit`, `shader_guard_preview_autofix`).
  - Fixed `MobileShaderCompilerAnalyzer.AuditCompiledShaderAsset` for Vulkan/GLES3x compilation: Unity packs all Vulkan/GLES3x shader stages under `ShaderType.Vertex` (querying `ShaderType.Fragment` silently returned empty bytecode and empty `ConstantBuffers`). Compiled `UnityPerMaterial` byte layouts now resolve accurately on real `.shader` and `.shadergraph` assets (e.g., URP/Lit 208B, ShaderGraph 176B, custom HLSL 60B).
  - Selected the primary multi-pass SRP subshader (`Sub[0]`) when headless `-batchmode`/`NullGfxDevice` activates a 1-pass fallback subshader, analyzed `pass.SourceCode` with cycle-safe project-local `#include` expansion (`ExpandProjectLocalIncludes`, skipping `Packages/com.unity.*` / built-in `.cginc` library headers) across both static and compiler audits, and filtered built-in mutually-exclusive stereo/engine keywords out of `GetPassKeywords` variant counts.
  - Hardened `AuditCompiledShaderAsset(null)` (returns `Warning` / score `0` instead of `Good`) and `shader_guard_preview_autofix` (rejects missing files and returns real compiled audit metrics rather than false `100 / Good` scores on `.shadergraph` JSON assets).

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
