# Mobile Shader Guard Sample Shaders

Import this sample via **Window > Package Manager > Mobile Shader Guard > Samples** to inspect a reference TBDR-optimal URP shader (`CleanMobileUnlit.shader`) demonstrating:
- Mandatory `float4` vertex positions (`SV_Position`) paired with pure `half` (`FP16`) fragment registers.
- Unconditional `CBUFFER_START(UnityPerMaterial)` SRP Batcher compliance.
- `#pragma shader_feature_local_fragment` artist toggles instead of global `#pragma multi_compile`.
