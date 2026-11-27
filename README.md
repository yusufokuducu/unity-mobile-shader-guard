# Unity Mobile Shader Guard: Compiler & HLSL Analyzer (`v2.0.1`)

[![CI](https://github.com/yusufokuducu/unity-mobile-shader-guard/actions/workflows/ci.yml/badge.svg)](https://github.com/yusufokuducu/unity-mobile-shader-guard/actions/workflows/ci.yml)
[![Unity 2022.3+ | Unity 6](https://img.shields.io/badge/Unity-2022.3%2B%20%7C%20Unity%206000.6-black?logo=unity)](https://unity.com)
[![Version](https://img.shields.io/badge/version-2.0.1-brightgreen.svg)](CHANGELOG.md)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Engine-backed **`UnityEditor.ShaderUtil.GetShaderData` compiler & stage-aware HLSL/ShaderGraph analyzer** for mobile TBDR GPUs (`Mali`, `Adreno`, `Apple GPU`), **safe Diff-Preview auto-fixer**, **`IPreprocessShaders` variant stripper**, **optional ARM `malioc` cycle inspector**, **virtualized UI Toolkit `Painter2D` dashboard**, and **dual-channel Live MCP Server**.

---

## What's New in v2.0.0

- **Real `ShaderUtil.GetShaderData` Compiler Backend (`MobileShaderCompilerAnalyzer`)**:
  - Preprocesses and compiles `.shader` and `.shadergraph` assets across all `#include` chains for Android Vulkan, verifying compiled `UnityPerMaterial` constant buffer byte sizes across passes.
- **Stage-Aware (Vertex vs Fragment) FP16 & Pass-Wise Variant Math**:
  - Distinguishes mandatory `float4 SV_Position` vertex math from fragment `half`/`real` ALU registers (`fragmentFp16Ratio`), sums `#pragma multi_compile` variants across passes instead of multiplying passes exponentially, and detects `#ifdef` branching inside `CBUFFER_START(UnityPerMaterial)`.
- **Global-Keyword-Safe Auto-Fixer & Unified Diff Preview**:
  - Preserves global URP/engine keywords (`_MAIN_LIGHT_SHADOWS*`, `_ADDITIONAL_LIGHTS*`, `DOTS_INSTANCING_ON`, `_RENDER_PASS_ENABLED`, `FOG_*`, `LIGHTMAP_*`) intact while converting artist pragmas to `shader_feature_local`, unifying conditional `UnityPerMaterial` blocks, and generating Before/After unified diffs.
- **Optional ARM `malioc` Hardware Cycle & Stack Spilling Analyzer**.
- **Dual-Channel Live MCP Server (`unity mcp` `[CliCommand]` + Secure `127.0.0.1` HTTP)** & **Virtualized 20,000+ Row `MultiColumnListView`**:
  - Zero-config `[CliCommand]` tools when `com.unity.pipeline` (`0.8.0-exp.1`) is installed (`shader_guard_scan`, `shader_guard_compile_audit`, `shader_guard_preview_autofix`).

---

## Installation (UPM & OpenUPM)

```text
https://github.com/yusufokuducu/unity-mobile-shader-guard.git
```

```bash
openupm add com.yusufokuducu.mobile-shader-guard
```

## Headless CI Quality Gates & Standalone Tests

```bash
unity -batchmode -quit -projectPath . -executeMethod YusufOkuducu.MobileShaderGuard.Editor.MobileShaderGuardCli.RunCiAudit -failOnCritical
dotnet test DotNetTests~/MobileShaderGuard.Tests.csproj
```

## License

MIT License — see [LICENSE](LICENSE).
