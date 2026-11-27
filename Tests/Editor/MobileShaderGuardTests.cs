using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using YusufOkuducu.MobileShaderGuard.Editor;

namespace YusufOkuducu.MobileShaderGuard.Tests
{
    public sealed class MobileShaderGuardTests
    {
        [Test]
        public void StaticAnalyzer_DetectsFp32RegisterPressureAndEarlyZDiscard()
        {
            const string badMobileShader = @"
Shader ""Custom/HeavyFoliage""
{
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            float4 _BaseColor;
            float _Cutoff;

            float4 frag(float2 uv : TEXCOORD0) : SV_Target
            {
                float4 col = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                float3 normal = float3(0, 1, 0);
                float3 viewDir = float3(0, 0, 1);
                float ndotl = dot(normal, viewDir);
                float spec = pow(ndotl, 32.0);
                float3 finalRgb = col.rgb * _BaseColor.rgb + float3(spec, spec, spec);
                clip(col.a - _Cutoff);
                return float4(finalRgb, col.a);
            }
            ENDHLSL
        }
    }
}";

            ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(badMobileShader, "Assets/HeavyFoliage.shader");

            Assert.AreEqual("Custom/HeavyFoliage", audit.shaderName);
            Assert.GreaterOrEqual(audit.fp32DeclarationsCount, 10);
            Assert.AreEqual(0, audit.fp16DeclarationsCount);
            Assert.AreEqual(1, audit.alphaTestDiscardCount);
            Assert.AreEqual(4, audit.multiCompileDirectiveCount);
            Assert.AreEqual(3 * 3 * 4 * 4, audit.estimatedKeywordBurstRiskScore);
            Assert.IsFalse(audit.hasSrpBatcherCBuffer);
            Assert.AreEqual(MobileShaderHazardSeverity.Critical, audit.severity);
            Assert.Less(audit.mobileReadinessScore, 50);
        }

        [Test]
        public void StaticAnalyzer_ApprovesCleanHalfPrecisionSrpBatcherShader_IncludingFloatVertexPositions()
        {
            const string cleanMobileShader = @"
Shader ""Custom/CleanMobileLit""
{
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _NORMALMAP
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            float4 vert(float4 posOS : POSITION, float2 uv0 : TEXCOORD0, float3 n : NORMAL, float4 t : TANGENT) : SV_Position
            {
                float4 worldPos = posOS;
                float4 clipPos = worldPos;
                float2 transformedUv = uv0 * float2(1.0, 1.0);
                float3 worldN = n;
                float4 worldT = t;
                return clipPos + float4(transformedUv, worldN.x, worldT.w) * 0.0;
            }

            half4 frag(half2 uv : TEXCOORD0) : SV_Target
            {
                half4 col = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                half3 lit = col.rgb * _BaseColor.rgb;
                return half4(lit, col.a);
            }
            ENDHLSL
        }
    }
}";

            ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(cleanMobileShader, "Assets/CleanMobileLit.shader");

            Assert.IsTrue(audit.hasSrpBatcherCBuffer);
            Assert.IsFalse(audit.hasMismatchedSrpBatcherCBuffer);
            Assert.AreEqual(0, audit.alphaTestDiscardCount);
            // Vertex shader has >10 float tokens, but fragment stage is 100% half precision -> must NOT be penalized!
            Assert.Greater(audit.fragmentFp16Ratio, 0.95f);
            Assert.AreEqual(MobileShaderHazardSeverity.Good, audit.severity);
            Assert.AreEqual(100, audit.mobileReadinessScore);
        }

        [Test]
        public void StaticAnalyzer_SumsVariantsAcrossPassesInsteadOfMultiplyingExponentially()
        {
            const string fourPassShader = @"
Shader ""Custom/FourPassUrpLit""
{
    SubShader
    {
        Pass
        {
            Name ""ForwardLit""
            HLSLPROGRAM
            #pragma multi_compile _ _A _B _C
            #pragma multi_compile _ _D _E _F
            CBUFFER_START(UnityPerMaterial) half4 _Col; CBUFFER_END
            half4 frag() : SV_Target { return _Col; }
            ENDHLSL
        }
        Pass
        {
            Name ""ShadowCaster""
            HLSLPROGRAM
            #pragma multi_compile _ _A _B _C
            #pragma multi_compile _ _D _E _F
            CBUFFER_START(UnityPerMaterial) half4 _Col; CBUFFER_END
            half4 frag() : SV_Target { return _Col; }
            ENDHLSL
        }
        Pass
        {
            Name ""DepthOnly""
            HLSLPROGRAM
            #pragma multi_compile _ _A _B _C
            #pragma multi_compile _ _D _E _F
            CBUFFER_START(UnityPerMaterial) half4 _Col; CBUFFER_END
            half4 frag() : SV_Target { return _Col; }
            ENDHLSL
        }
        Pass
        {
            Name ""DepthNormals""
            HLSLPROGRAM
            #pragma multi_compile _ _A _B _C
            #pragma multi_compile _ _D _E _F
            CBUFFER_START(UnityPerMaterial) half4 _Col; CBUFFER_END
            half4 frag() : SV_Target { return _Col; }
            ENDHLSL
        }
    }
}";

            ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(fourPassShader, "Assets/FourPassUrpLit.shader");
            Assert.AreEqual(4, audit.passCount);
            // Each pass has 4 * 4 = 16 variants; 4 passes summed = 64 (NOT 16^4 = 65,536!)
            Assert.AreEqual(64, audit.estimatedKeywordBurstRiskScore);
        }

        [Test]
        public void StaticAnalyzer_DetectsSrpBatcherCBufferMismatchConditionalIfdefAndSvDepth()
        {
            const string mismatchedShader = @"
Shader ""Custom/MismatchedPasses""
{
    SubShader
    {
        Pass
        {
            Name ""ForwardLit""
            HLSLPROGRAM
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                #ifdef _FEATURE_ON
                half _ConditionalProp;
                #endif
                half _Smoothness;
            CBUFFER_END
            half4 frag(out float outDepth : SV_Depth) : SV_Target
            {
                outDepth = 0.5;
                return _BaseColor;
            }
            ENDHLSL
        }
        Pass
        {
            Name ""ShadowCaster""
            HLSLPROGRAM
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}";

            ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(mismatchedShader, "Assets/MismatchedPasses.shader");

            Assert.IsTrue(audit.hasSrpBatcherCBuffer);
            Assert.AreEqual(2, audit.cbufferPassCount);
            Assert.IsTrue(audit.hasMismatchedSrpBatcherCBuffer);
            Assert.IsTrue(audit.hasConditionalPreprocessorInCBuffer);
            Assert.IsTrue(audit.hasSvDepthOutput);
            Assert.AreEqual(MobileShaderHazardSeverity.Critical, audit.severity);
        }

        [Test]
        public void StaticAnalyzer_DetectsInLoopTextureFetchWithoutExplicitLod()
        {
            const string loopShader = @"
Shader ""Custom/BlurLoop""
{
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END
            half4 frag(half2 uv : TEXCOORD0) : SV_Target
            {
                half4 acc = 0;
                for (int i = 0; i < 4; i++)
                {
                    acc += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                    acc += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0);
                }
                return acc * _Tint;
            }
            ENDHLSL
        }
    }
}";

            ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(loopShader, "Assets/BlurLoop.shader");

            Assert.AreEqual(1, audit.dynamicLoopCount);
            Assert.AreEqual(2, audit.textureSampleCount);
            Assert.AreEqual(1, audit.textureSampleInLoopCount);
            Assert.AreEqual(MobileShaderHazardSeverity.Critical, audit.severity);
        }

        [Test]
        public void StaticAnalyzer_IgnoresCommentsStringLiteralsAndHandlesEmptyInput()
        {
            ShaderSourceAuditResult emptyAudit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(null, null);
            Assert.AreEqual(MobileShaderHazardSeverity.Good, emptyAudit.severity);
            Assert.AreEqual("<Memory>", emptyAudit.shaderName);

            const string commentedOutHazards = @"
Shader ""Custom/CommentSafe""
{
    Properties
    {
        _Prop (""float clip(x) discard ddx(x)"", Float) = 1.0
    }
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            // float4 a; clip(x); discard; #pragma multi_compile A B C D E
            /* float4 b; float4 c; float4 d; float4 e; float4 f; float4 g; float4 h; float4 i; float4 j; */
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END
            half4 frag() : SV_Target { return _Color; }
            ENDHLSL
        }
    }
}";

            ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(commentedOutHazards, "Assets/CommentSafe.shader");
            Assert.AreEqual(0, audit.fp32DeclarationsCount);
            Assert.AreEqual(0, audit.alphaTestDiscardCount);
            Assert.AreEqual(0, audit.multiCompileDirectiveCount);
            Assert.AreEqual(MobileShaderHazardSeverity.Good, audit.severity);
        }

        [Test]
        public void StripProfile_PreservesNativeRenderPassKeywordByDefaultAndStripsForbiddenCombinations()
        {
            var profile = ScriptableObject.CreateInstance<MobileShaderStripProfile>();
            try
            {
                HashSet<string> forbidden = profile.BuildEffectiveForbiddenKeywordSet();

                Assert.IsTrue(forbidden.Contains("EDITOR_VISUALIZATION"));
                Assert.IsFalse(forbidden.Contains(" EDITOR_VISUALIZATION"));
                // CRITICAL TBDR FIX: _RENDER_PASS_ENABLED must NOT be stripped by default!
                Assert.IsFalse(forbidden.Contains("_RENDER_PASS_ENABLED"));

                bool stripWhitelisted = profile.ShouldStripVariant(
                    "Sprites/Default",
                    "ForwardLit",
                    new[] { "DEBUG_DISPLAY", "_SHADOWS_SOFT" },
                    forbidden,
                    out _);
                Assert.IsFalse(stripWhitelisted);

                bool stripPass = profile.ShouldStripVariant(
                    "Universal Render Pipeline/Lit",
                    "GBuffer",
                    Array.Empty<string>(),
                    forbidden,
                    out string passReason);
                Assert.IsTrue(stripPass);
                Assert.AreEqual("ForbiddenPass:GBuffer", passReason);

                profile.stripAdditionalLightShadows = false;
                profile.stripMainLightCascadeShadows = false;
                forbidden = profile.BuildEffectiveForbiddenKeywordSet();

                bool stripCascadeAlone = profile.ShouldStripVariant(
                    "Universal Render Pipeline/Lit",
                    "ForwardLit",
                    new[] { "_MAIN_LIGHT_SHADOWS_CASCADE" },
                    forbidden,
                    out _);
                Assert.IsFalse(stripCascadeAlone);

                bool stripBothTogether = profile.ShouldStripVariant(
                    "Universal Render Pipeline/Lit",
                    "ForwardLit",
                    new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_ADDITIONAL_LIGHT_SHADOWS" },
                    forbidden,
                    out string pairReason);
                Assert.IsTrue(stripBothTogether);
                Assert.AreEqual("ForbiddenPair:_MAIN_LIGHT_SHADOWS_CASCADE+_ADDITIONAL_LIGHT_SHADOWS", pairReason);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void ReportExporters_GenerateValidMarkdownAndCsv()
        {
            var r = MobileHlslStaticAnalyzer.AnalyzeShaderSource(
                @"Shader ""Custom/Test"" { SubShader { Pass { HLSLPROGRAM half4 frag() : SV_Target { return 0; } ENDHLSL } } }",
                "Assets/Test.shader");

            string csv = MobileHlslStaticAnalyzer.ExportAuditResultsToCsv(new[] { r });
            string md = MobileHlslStaticAnalyzer.ExportAuditResultsToMarkdown(new[] { r });

            StringAssert.Contains("Custom/Test", csv);
            StringAssert.Contains("Custom/Test", md);
            StringAssert.Contains("Mobile Shader Guard", md);
        }

        [Test]
        public void StaticAnalyzer_HandlesUrlSlashesInsideStringsAndPreprocessorIfZeroBlocks()
        {
            const string shaderWithUrlAndIfZero = @"
Shader ""Custom/UrlAndIfZeroShader""
{
    Properties
    {
        _DocUrl (""https://docs.unity3d.com/Manual/* Precision */"", Float) = 1.0
    }
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness;
            CBUFFER_END

            #if 0
                float4 _Dead1, _Dead2, _Dead3, _Dead4, _Dead5, _Dead6, _Dead7, _Dead8, _Dead9, _Dead10;
                void DeadFunc(out float d : SV_Depth) { clip(-1); d = 0.5; }
            #else
                half4 frag(half2 uv : TEXCOORD0) : SV_Target
                {
                    return _BaseColor * _Smoothness;
                }
            #endif
            ENDHLSL
        }
        Pass
        {
            HLSLPROGRAM
            CBUFFER_START(UnityPerMaterial)
                half4   _BaseColor ;
                half    _Smoothness ;
            CBUFFER_END
            half4 frag() : SV_Target { return _BaseColor; }
            ENDHLSL
        }
    }
    Fallback ""Hidden/Universal Render Pipeline/FallbackError""
}";

            ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(shaderWithUrlAndIfZero, "Assets/UrlAndIfZeroShader.shader");

            Assert.AreEqual("Custom/UrlAndIfZeroShader", audit.shaderName);
            Assert.AreEqual(0, audit.fp32DeclarationsCount);
            Assert.GreaterOrEqual(audit.fp16DeclarationsCount, 4);
            Assert.AreEqual(0, audit.alphaTestDiscardCount);
            Assert.IsFalse(audit.hasSvDepthOutput);
            Assert.IsTrue(audit.hasSrpBatcherCBuffer);
            Assert.IsFalse(audit.hasMismatchedSrpBatcherCBuffer);
            Assert.AreEqual(MobileShaderHazardSeverity.Good, audit.severity);
        }

        [Test]
        public void StaticAnalyzer_DetectsDoWhileLoopsAndDoesNotDoubleCountNestedLoops()
        {
            const string nestedAndDoWhileShader = @"
Shader ""Custom/NestedAndDoWhile""
{
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END
            half4 frag(half2 uv : TEXCOORD0) : SV_Target
            {
                half4 acc = 0;
                for (int x = 0; x < 2; x++)
                {
                    for (int y = 0; y < 2; y++)
                    {
                        acc += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                    }
                }

                int k = 0;
                do
                {
                    acc += tex2D(_SecondTex, uv);
                    k++;
                } while (k < 2);

                return acc * _Tint;
            }
            ENDHLSL
        }
    }
}";

            ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderSource(nestedAndDoWhileShader, "Assets/NestedAndDoWhile.shader");

            Assert.AreEqual(3, audit.dynamicLoopCount);
            Assert.AreEqual(2, audit.textureSampleCount);
            Assert.AreEqual(2, audit.textureSampleInLoopCount);
        }

        [Test]
        public void McpBridge_AutoFixShaderSource_PreservesGlobalUrpKeywordsEvenUnderHighVariantBurst()
        {
            const string urpLitWithArtistAndGlobalPragmas = @"
Shader ""Custom/UrpLitSafeFix""
{
    SubShader
    {
        Pass
        {
            Name ""ForwardLit""
            HLSLPROGRAM
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile _ _ARTIST_RIM _ARTIST_GLOW _ARTIST_SPARKLE _ARTIST_PULSE
            #pragma multi_compile _ _CUSTOM_TINT_A _CUSTOM_TINT_B _CUSTOM_TINT_C
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                #ifdef _ARTIST_RIM
                half _RimPower;
                #else
                half _FallbackRim;
                #endif
            CBUFFER_END

            half4 frag(half2 uv : TEXCOORD0) : SV_Target
            {
                half4 acc = 0;
                for (int i = 0; i < 4; i++)
                {
                    acc += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                }
                return acc * _BaseColor;
            }
            ENDHLSL
        }
    }
}";

            ShaderAutoFixReport fixReport = MobileShaderGuardMcpBridge.AutoFixShaderSource(
                urpLitWithArtistAndGlobalPragmas,
                "Assets/UrpLitSafeFix.shader");

            Assert.IsTrue(fixReport.modified);
            // Burst score before fix is 3 * 3 * 2 * 5 * 4 = 360 (>= 64!), yet global URP keywords MUST remain multi_compile!
            Assert.GreaterOrEqual(fixReport.beforeAudit.estimatedKeywordBurstRiskScore, 64);
            Assert.AreEqual(3, fixReport.skippedGlobalMultiCompileCount);
            StringAssert.Contains("#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE", fixReport.patchedSource);
            StringAssert.Contains("#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS", fixReport.patchedSource);
            StringAssert.Contains("#pragma multi_compile _ DOTS_INSTANCING_ON", fixReport.patchedSource);

            // Artist pragmas ARE converted to shader_feature_local
            StringAssert.Contains("#pragma shader_feature_local _ _ARTIST_RIM _ARTIST_GLOW _ARTIST_SPARKLE _ARTIST_PULSE", fixReport.patchedSource);
            StringAssert.Contains("#pragma shader_feature_local _ _CUSTOM_TINT_A _CUSTOM_TINT_B _CUSTOM_TINT_C", fixReport.patchedSource);

            // Conditional #ifdef inside UnityPerMaterial hoisted unconditionally preserving BOTH branches' fields!
            Assert.IsFalse(fixReport.afterAudit.hasConditionalPreprocessorInCBuffer);
            StringAssert.Contains("half _RimPower;", fixReport.patchedSource);
            StringAssert.Contains("half _FallbackRim;", fixReport.patchedSource);

            // Unified Diff generated
            StringAssert.Contains("--- a/Assets/UrpLitSafeFix.shader", fixReport.unifiedDiff);
            StringAssert.Contains("+++ b/Assets/UrpLitSafeFix.shader", fixReport.unifiedDiff);
            StringAssert.Contains("+                    acc += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0);", fixReport.unifiedDiff);
        }

        [Test]
        public void MaliocRunner_ParsesHardwareRegistersStackSpillingAndCycles()
        {
            const string mockMaliocJson = @"
{
  ""shaders"": [
    {
      ""hardware"": { ""core"": ""Mali-G715"" },
      ""variants"": [
        {
          ""properties"": {
            ""num_work_registers"": 48,
            ""num_uniform_registers"": 16,
            ""has_stack_spilling"": true,
            ""num_stack_spilling_bytes"": 32
          },
          ""performance"": {
            ""pipelines"": [ ""fma"", ""cvt"", ""sfu"", ""load_store"", ""texture"" ],
            ""longest_path_cycles"": {
              ""bound_pipelines"": [ ""texture"" ],
              ""cycle_count"": [ 12.5, 3.0, 1.5, 2.0, 18.0 ]
            },
            ""fma"": 12.5,
            ""cvt"": 3.0,
            ""sfu"": 1.5,
            ""load_store"": 2.0,
            ""texture"": 18.0
          }
        }
      ]
    }
  ]
}";

            try
            {
                MobileShaderCompilerAnalyzer.SetProcessRunnerForTesting((_, __) => (0, mockMaliocJson, string.Empty));
                MaliocCycleMetrics m = MobileShaderCompilerAnalyzer.RunMaliocFragmentAudit("Assets/Heavy.frag", "Mali-G715");
                Assert.IsTrue(m.executed);
                Assert.AreEqual(48, m.workRegisters);
                Assert.IsTrue(m.hasStackSpilling);
                Assert.AreEqual(32, m.stackSpillBytes);
                Assert.AreEqual(12.5f, m.fmaCycles, 0.01f);
                Assert.AreEqual(18.0f, m.textureCycles, 0.01f);
                Assert.AreEqual("texture", m.boundPipeline);
            }
            finally
            {
                MobileShaderCompilerAnalyzer.SetProcessRunnerForTesting(null);
            }
        }

        [Test]
        public void McpBridge_And_LiveServer_HandleJsonRpcNotificationsSecurityAndPathTraversal()
        {
            string initRes = MobileShaderGuardMcpBridge.HandleJsonRpcRequest(
                @"{""jsonrpc"":""2.0"",""id"":1,""method"":""initialize""}");
            StringAssert.Contains(@"""protocolVersion"":""2024-11-05""", initRes);
            StringAssert.Contains(@"""version"":""2.0.1""", initRes);

            Assert.AreEqual(string.Empty, MobileShaderGuardMcpBridge.HandleJsonRpcRequest(
                @"{""jsonrpc"":""2.0"",""method"":""notifications/initialized""}"));

            StringAssert.Contains(@"""result"":{}", MobileShaderGuardMcpBridge.HandleJsonRpcRequest(
                @"{""jsonrpc"":""2.0"",""id"":2,""method"":""ping""}"));

            string traversalErr = MobileShaderGuardMcpBridge.HandleJsonRpcRequest(
                @"{""jsonrpc"":""2.0"",""id"":3,""method"":""tools/call"",""params"":{""name"":""shader_guard.scan_directory"",""arguments"":{""rootDirectory"":""../Secret""}}}");
            StringAssert.Contains("-32602", traversalErr);

            Task.Run(async () =>
            {
                using (var server = new MobileShaderGuardMcpLiveServer(dispatchDirectlyOnBackgroundThreadForTests: true))
                {
                    server.Start(0, "guard-token-xyz");
                    using (var http = new HttpClient())
                    {
                        var unauth = await http.PostAsync(server.EndpointUrl, new StringContent(@"{""jsonrpc"":""2.0"",""id"":1,""method"":""ping""}", Encoding.UTF8, "application/json"));
                        Assert.AreEqual(HttpStatusCode.Unauthorized, unauth.StatusCode);

                        var okReq = new HttpRequestMessage(HttpMethod.Post, server.EndpointUrl)
                        {
                            Content = new StringContent(@"{""jsonrpc"":""2.0"",""id"":5,""method"":""tools/list""}", Encoding.UTF8, "application/json")
                        };
                        okReq.Headers.Add("Mcp-Session-Id", "guard-token-xyz");
                        var okResp = await http.SendAsync(okReq);
                        Assert.AreEqual(HttpStatusCode.OK, okResp.StatusCode);
                        string body = await okResp.Content.ReadAsStringAsync();
                        StringAssert.Contains("shader_guard.compile_audit_shader_asset", body);
                        StringAssert.Contains("shader_guard.run_malioc_cycle_audit", body);
                    }
                }
            }).GetAwaiter().GetResult();
        }

        [Test]
        public void UiToolkitWindow_SupportsVirtualized20kRowsDiffPreviewAndFiltering()
        {
            var rGood = MobileHlslStaticAnalyzer.AnalyzeShaderSource(
                @"Shader ""Custom/GoodMobile"" { SubShader { Pass { HLSLPROGRAM CBUFFER_START(UnityPerMaterial) half4 _C; CBUFFER_END half4 frag() : SV_Target { return _C; } ENDHLSL } } }",
                "Assets/GoodMobile.shader");

            var rCritical = MobileHlslStaticAnalyzer.AnalyzeShaderSource(
                @"Shader ""Custom/CriticalDepth"" { SubShader { Pass { HLSLPROGRAM half4 frag(out float d : SV_Depth) : SV_Target { d = 0.5; return 0; } ENDHLSL } } }",
                "Assets/CriticalDepth.shader");

            var win = ScriptableObject.CreateInstance<MobileShaderGuardWindow>();
            try
            {
                win.CreateGUI();
                Assert.Greater(win.rootVisualElement.childCount, 0);
                Assert.IsNotNull(win.VirtualizedTableView);

                win.SetAuditResults(new[] { rGood, rCritical });
                Assert.AreEqual(2, win.GetFilteredResults().Count);

                win.SetMinimumSeverityFilter(MobileShaderHazardSeverity.Critical);
                Assert.AreEqual(1, win.GetFilteredResults().Count);
                Assert.AreEqual("Custom/CriticalDepth", win.GetFilteredResults()[0].shaderName);

                win.SetMinimumSeverityFilter(MobileShaderHazardSeverity.Good);
                win.SetSearchFilter("GoodMobile");
                Assert.AreEqual(1, win.GetFilteredResults().Count);

                // Diff preview check
                ShaderAutoFixReport diffRep = win.PreviewShaderDiff(
                    "Shader \"Custom/Diff\"\n{\nSubShader\n{\nPass\n{\nHLSLPROGRAM\n#pragma multi_compile _ _MY_ARTIST_KW\nCBUFFER_START(UnityPerMaterial)\nhalf4 _C;\nCBUFFER_END\nhalf4 frag() : SV_Target { return _C; }\nENDHLSL\n}\n}\n}",
                    "Assets/Diff.shader");
                Assert.IsTrue(diffRep.modified);
                StringAssert.Contains("shader_feature_local", diffRep.unifiedDiff);

                // 20,000-row virtualized stress check
                var list20k = new List<ShaderSourceAuditResult>(20000);
                for (int i = 0; i < 20000; i++)
                {
                    list20k.Add(new ShaderSourceAuditResult
                    {
                        shaderName = $"Shader_{i}",
                        assetPath = $"Assets/Shader_{i}.shader",
                        severity = MobileShaderHazardSeverity.Good,
                        mobileReadinessScore = 100,
                        fragmentFp16Ratio = 1f
                    });
                }
                win.SetSearchFilter(string.Empty);
                win.SetAuditResults(list20k);
                Assert.AreEqual(20000, win.VirtualizedTableView.itemsSource.Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(win);
            }
        }

        [Test]
        public void McpBridge_AutoFix_HandlesNestedUvParensCrlfMultiDeclarationsAndJsonKeyOrdering()
        {
            string complexShader =
                "Shader \"Custom/ComplexAutoFix\"\r\n" +
                "{\r\n" +
                "    SubShader\r\n" +
                "    {\r\n" +
                "        Pass\r\n" +
                "        {\r\n" +
                "            HLSLPROGRAM\r\n" +
                "            #pragma multi_compile _ _CUSTOM_A _CUSTOM_B _CUSTOM_C\r\n" +
                "            #pragma multi_compile_local_fragment _ _FEAT_X _FEAT_Y _FEAT_Z\r\n" +
                "            CBUFFER_START(UnityPerMaterial)\r\n" +
                "                /*\r\n" +
                "                half4 _CommentedOutDeadProp;\r\n" +
                "                */\r\n" +
                "                half4 _BaseColor, _SpecColor;\r\n" +
                "            CBUFFER_END\r\n" +
                "            half4 frag(half2 uv : TEXCOORD0) : SV_Target\r\n" +
                "            {\r\n" +
                "                half4 acc = 0;\r\n" +
                "                for (int i = 0; i < 3; i++)\r\n" +
                "                    acc += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + half2(i * 0.01, 0));\r\n" +
                "                int k = 0;\r\n" +
                "                do { acc += tex2D(_SecondTex, uv + half2(0, k)); k++; } while (k < 2);\r\n" +
                "                return acc * _BaseColor * _SpecColor;\r\n" +
                "            }\r\n" +
                "            ENDHLSL\r\n" +
                "        }\r\n" +
                "        Pass\r\n" +
                "        {\r\n" +
                "            HLSLPROGRAM\r\n" +
                "            CBUFFER_START(UnityPerMaterial)\r\n" +
                "                half4 _BaseColor;\r\n" +
                "            CBUFFER_END\r\n" +
                "            half4 frag() : SV_Target { return _BaseColor; }\r\n" +
                "            ENDHLSL\r\n" +
                "        }\r\n" +
                "    }\r\n" +
                "}\r\n";

            ShaderAutoFixReport report = MobileShaderGuardMcpBridge.AutoFixShaderSource(complexShader, "Assets/ComplexAutoFix.shader");

            Assert.IsTrue(report.modified);
            StringAssert.Contains("half4 _BaseColor;", report.patchedSource);
            StringAssert.Contains("half4 _SpecColor;", report.patchedSource);
            StringAssert.DoesNotContain("_CommentedOutDeadProp", report.AfterCBufferSectionOrSource());
            Assert.IsFalse(report.afterAudit.hasMismatchedSrpBatcherCBuffer);

            StringAssert.Contains("SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv + half2(i * 0.01, 0), 0)", report.patchedSource);
            StringAssert.Contains("tex2Dlod(_SecondTex, float4(uv + half2(0, k), 0, 0))", report.patchedSource);
            Assert.AreEqual(0, report.afterAudit.textureSampleInLoopCount);

            Assert.AreEqual(0, report.afterAudit.multiCompileDirectiveCount);
            Assert.AreEqual(2, report.afterAudit.shaderFeatureDirectiveCount);
            StringAssert.Contains("#pragma shader_feature_local _ _CUSTOM_A _CUSTOM_B _CUSTOM_C", report.patchedSource);
            StringAssert.Contains("#pragma shader_feature_local_fragment _ _FEAT_X _FEAT_Y _FEAT_Z", report.patchedSource);

            string decoyJsonRpc =
                "{\"jsonrpc\":\"2.0\",\"method\":\"tools/call\",\"params\":{\"arguments\":{\"source\":\"Shader \\\"Custom/Decoy\\\" { /* \\\"id\\\": 999, \\\"name\\\": \\\"evil.tool\\\", \\\"method\\\": \\\"hack\\\" */ SubShader { Pass { HLSLPROGRAM CBUFFER_START(UnityPerMaterial) half4 _C; CBUFFER_END half4 frag() : SV_Target { return _C; } ENDHLSL } } }\",\"assetPath\":\"Assets/Decoy.shader\"},\"name\":\"shader_guard.audit_shader_source\"},\"id\":42}";
            string rpcResponse = MobileShaderGuardMcpBridge.HandleJsonRpcRequest(decoyJsonRpc);
            StringAssert.Contains("\"id\":42", rpcResponse);
            StringAssert.Contains("\"shaderName\":\"Custom/Decoy\"", rpcResponse);
            StringAssert.Contains("\"isError\":false", rpcResponse);

            Assert.IsNotNull(typeof(MobileShaderGuardCli).GetMethod("RunMcpAuditJson", Type.EmptyTypes));
        }

        [Test]
        public void LocalIncludeExpander_DetectsHazardsAndCBufferInsideIncludedHlslAndHandlesCycles()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "MobileShaderGuardIncludeTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string commonPath = Path.Combine(tempDir, "CustomLogic.hlsl");
                string cyclicPath = Path.Combine(tempDir, "CycleB.hlsl");
                string shaderPath = Path.Combine(tempDir, "UsingInclude.shader");

                File.WriteAllText(commonPath, @"
#include ""CycleB.hlsl""
CBUFFER_START(UnityPerMaterial)
    float4 _BaseColor;
    #ifdef _COND_BREAK
    float4 _Extra;
    #endif
CBUFFER_END
float4 ComputeFrag(float2 uv)
{
    float4 a = _BaseColor;
    float4 b = a * 2.0; float4 c = b + a; float4 d = c * b; float4 e = d + c;
    float4 f = e * d; float4 g = f + e; float4 h = g * f; float4 k = h + g;
    for (int i = 0; i < 4; i++) { a += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv); }
    clip(a.a - 0.5);
    return a + k;
}
");
                File.WriteAllText(cyclicPath, @"#include ""CustomLogic.hlsl""");
                File.WriteAllText(shaderPath, @"
Shader ""Custom/UsingInclude""
{
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include ""Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl""
            #include ""CustomLogic.hlsl""
            float4 vert(float4 p : POSITION) : SV_Position { return p; }
            float4 frag(float2 uv : TEXCOORD0) : SV_Target { return ComputeFrag(uv); }
            ENDHLSL
        }
    }
}
");

                ShaderSourceAuditResult audit = MobileHlslStaticAnalyzer.AnalyzeShaderFile(shaderPath);
                Assert.IsTrue(audit.hasSrpBatcherCBuffer, "UnityPerMaterial inside local #include must be detected.");
                Assert.IsTrue(audit.hasConditionalPreprocessorInCBuffer, "#ifdef inside included UnityPerMaterial must be detected.");
                Assert.AreEqual(1, audit.alphaTestDiscardCount, "clip() inside local #include must be detected.");
                Assert.AreEqual(1, audit.textureSampleInLoopCount, "In-loop SAMPLE_TEXTURE2D inside local #include must be detected.");
                Assert.AreEqual(MobileShaderHazardSeverity.Critical, audit.severity);

                // Null shader passed to AuditCompiledShaderAsset must NOT report Good!
                ShaderSourceAuditResult nullAudit = MobileShaderCompilerAnalyzer.AuditCompiledShaderAsset(null, "Assets/Missing.shader");
                Assert.AreEqual(MobileShaderHazardSeverity.Warning, nullAudit.severity);
                Assert.AreEqual(0, nullAudit.mobileReadinessScore);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }
    }

    internal static class TestReportExtensions
    {
        public static string AfterCBufferSectionOrSource(this ShaderAutoFixReport report)
        {
            int idx = report.patchedSource.LastIndexOf("CBUFFER_START", StringComparison.Ordinal);
            return idx >= 0 ? report.patchedSource.Substring(idx) : report.patchedSource;
        }
    }
}
