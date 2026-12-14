// 탐사기지 건설·강화 연출용 페이드 셰이더: 기지가 투명(0)에서 불투명(1)으로 나타난다 (2026-12-15, 사용자 요청.
// 예전에는 높이를 0→1로 늘려 기지가 땅에서 솟아났다). 연출 동안에만 기지 재질을 이 셰이더로 바꿔 끼우고, 끝나면 원래 재질로 돌린다.
// 색은 glTF 기지 모델의 셰이더(glTF/PbrMetallicRoughness, glTFast)와 같은 코드(같은 include 파일)로 그린다:
// 속성 이름도 같아서 원래 재질을 복제해 셰이더만 바꾸면 텍스처·색·금속·거칠기가 그대로 넘어오고, 원래 재질로 돌아갈 때 모습이 튀지 않는다.
// (처음에는 Standard 표면 셰이더로 따로 계산했더니 기지가 텍스처 없이 한 색(청록 금속)으로 보였다)
//  1) 깊이만 먼저 쓴다: 반투명한 동안에도 맨 앞면만 보인다 (안쪽 면·뒷면이 겹쳐 비치지 않게).
//     덜 보일수록 깊이를 시선 뒤쪽으로 밀어서 쓴다(_DepthPush): 거의 투명한 기지가 그 뒤의 비계·용접 불꽃·고리를 가리지 않게
//  2) 색: glTF 셰이더의 반투명(Fade) 모드와 같다. 알파 = baseColorFactor.a (텍스처 알파는 쓰지 않는다: 불투명 모델이라 의미 없는 값일 수 있다)
//     텍스처 키워드는 셰이더 안에서 정해 둔다 (실행 중에 만드는 재질이라 shader_feature 변형이 빌드에서 빠질 수 있어서).
//     텍스처가 없는 재질은 기본값(흰색·평평한 법선)이 들어가 원래 셰이더의 '텍스처 없음'과 같은 값이 된다
//  3) 그림자: _Fade 비율만큼만 점으로 솎아 그려 그림자도 기지와 함께 서서히 진해진다
Shader "Homebound/BaseFade"
{
    Properties
    {
        [MainColor] baseColorFactor ("Base Color", Color) = (1,1,1,1)
        [MainTexture] baseColorTexture ("Base Color Tex", 2D) = "white" {}
        baseColorTexture_Rotation ("Base Color Tex Rotation", Vector) = (0,0,0,0)
        [Enum(UV0,0,UV1,1)] baseColorTexture_texCoord ("Base Color Tex UV", Float) = 0
        alphaCutoff ("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        roughnessFactor ("Roughness", Range(0.0, 1.0)) = 1
        [Gamma] metallicFactor ("Metallic", Range(0.0, 1.0)) = 1.0
        metallicRoughnessTexture ("Metallic-Roughness Tex", 2D) = "white" {}
        metallicRoughnessTexture_Rotation ("Metallic-Roughness Map Rotation", Vector) = (0,0,0,0)
        [Enum(UV0,0,UV1,1)] metallicRoughnessTexture_texCoord ("Metallic-Roughness Tex UV", Float) = 0
        normalTexture_scale ("Normal Scale", Float) = 1.0
        [Normal] normalTexture ("Normal Tex", 2D) = "bump" {}
        normalTexture_Rotation ("Normal Tex Rotation", Vector) = (0,0,0,0)
        [Enum(UV0,0,UV1,1)] normalTexture_texCoord ("Normal Tex UV", Float) = 0
        occlusionTexture_strength ("Occlusion Strength", Range(0.0, 1.0)) = 1.0
        occlusionTexture ("Occlusion Tex", 2D) = "white" {}
        occlusionTexture_Rotation ("Occlusion Tex Rotation", Vector) = (0,0,0,0)
        [Enum(UV0,0,UV1,1)] occlusionTexture_texCoord ("Occlusion Tex UV", Float) = 0
        [HDR] emissiveFactor ("Emissive", Color) = (0,0,0)
        emissiveTexture ("Emission Tex", 2D) = "white" {}
        emissiveTexture_Rotation ("Emission Tex Rotation", Vector) = (0,0,0,0)
        [Enum(UV0,0,UV1,1)] emissiveTexture_texCoord ("Emission Tex UV", Float) = 0
        [HideInInspector] _Mode ("__mode", Float) = 2.0
        [HideInInspector] _SrcBlend ("__src", Float) = 5.0
        [HideInInspector] _DstBlend ("__dst", Float) = 10.0
        [HideInInspector] _ZWrite ("__zw", Float) = 0.0
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode ("Cull Mode", Float) = 2.0
        _Fade ("Fade (0 투명 ~ 1 불투명, 그림자용)", Range(0, 1)) = 1
        _DepthPush ("Depth Push (m)", Float) = 0
    }

    CGINCLUDE
        #define UNITY_SETUP_BRDF_INPUT MetallicSetup
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PerformanceChecks" = "False" }
        LOD 300

        // 1) 깊이만
        Pass
        {
            Name "FADEDEPTH"
            ZWrite On
            ColorMask 0
            Cull [_CullMode]

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _DepthPush;

            struct v2f { float4 pos : SV_POSITION; };

            v2f vert (float4 vertex : POSITION)
            {
                v2f o;
                float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xyz;
                float3 ray = w - _WorldSpaceCameraPos;
                float dist = length(ray);
                // 시선 방향으로만 민다: 화면에서 보이는 모양은 그대로, 깊이만 뒤로 간다.
                // 0.03m + 거리의 0.04%는 늘 민다: 색 단계(진짜 깊이)가 이 깊이와 같아 점점이 빠지는 일(깊이 다툼)이 없게
                w += ray / max(dist, 1e-4) * (_DepthPush + 0.03 + dist * 0.0004);
                o.pos = mul(UNITY_MATRIX_VP, float4(w, 1.0));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target { return 0; }
            ENDCG
        }

        // 2) 색: 해·주 조명 (glTF 셰이더의 FORWARD와 같은 코드, 반투명)
        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull [_CullMode]

            CGPROGRAM
            #pragma target 3.0
            #define _NORMALMAP 1
            #define _EMISSION 1
            #define _METALLICGLOSSMAP 1
            #define _OCCLUSION 1
            #define _ALPHABLEND_ON 1
            #define _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A 1   // glTF 코드에서는 알파를 baseColorFactor.a에서만 가져오게 하는 데만 쓰인다
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma vertex vertBase
            #pragma fragment fragBaseFacing
            #include "Packages/com.unity.cloud.gltfast/Runtime/Shader/Built-In/glTFIncludes/glTFUnityStandardCoreForward.cginc"
            ENDCG
        }

        // 2-2) 색: 그 밖의 조명 (glTF 셰이더의 FORWARD_DELTA와 같은 코드)
        Pass
        {
            Name "FORWARD_DELTA"
            Tags { "LightMode" = "ForwardAdd" }
            Blend SrcAlpha One
            Fog { Color (0,0,0,0) }
            ZWrite Off
            ZTest LEqual
            Cull [_CullMode]

            CGPROGRAM
            #pragma target 3.0
            #define _NORMALMAP 1
            #define _METALLICGLOSSMAP 1
            #define _OCCLUSION 1
            #define _ALPHABLEND_ON 1
            #define _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A 1
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog
            #pragma vertex vertAdd
            #pragma fragment fragAddFacing
            #include "Packages/com.unity.cloud.gltfast/Runtime/Shader/Built-In/glTFIncludes/glTFUnityStandardCoreForward.cginc"
            ENDCG
        }

        // 3) 그림자
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            Cull [_CullMode]

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            float _Fade;

            struct v2f { V2F_SHADOW_CASTER; };

            v2f vert (appdata_base v)
            {
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                // 그림자 지도 픽셀마다 문턱을 흩어(Interleaved Gradient Noise) _Fade 비율만큼만 남긴다
                float n = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715))));
                clip(_Fade - n - 0.001);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    FallBack Off
}
