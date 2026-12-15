# HOMEBOUND 이펙트용 Shader Graph(HbVfxSprite.shadergraph)를 만든다.
# 내장 렌더 파이프라인(Built-in) 대상, Unlit, 투명, Additive(SrcAlpha One) — 예전 Legacy Particles/Additive와 같은 섞기 방식이라
# _MainTex · _TintColor · 정점 색을 쓰는 기존 코드가 그대로 동작한다.
# 그래프 구성: 속성 노드 8개 + UV · 정점 색 · 시간 노드 → Custom Function(HbVfx) → Base Color / Alpha
#   검은 바탕 잘라내기(_BlackCut): 검은 바탕 PNG의 옅은 회색 안개가 사각형으로 보이던 것을 없앤다
#   가장자리 흐리기(_EdgeFade): 사각 판 테두리가 보이지 않게 UV 끝을 부드럽게 0으로
#   흰 심(_CoreBoost): 밝은 가운데를 흰색 쪽으로 (가산 이펙트가 단색으로 탁해 보이지 않게)
#   흐르는 띠(_ScanAmt/_ScanFreq/_ScanSpeed): 빛 기둥에 위로 흐르는 스캔 줄 (기본 0 = 꺼짐)
# 사용: python Tools/make_vfx_shadergraph.py  → Assets/Resources/Shaders/HbVfxSprite.shadergraph
import json, os, uuid

OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Shaders", "HbVfxSprite.shadergraph")
objs = []

def oid():
    return uuid.uuid4().hex

def add(o):
    objs.append(o)
    return o["m_ObjectId"]

def draw(x, y, w=160.0, h=120.0):
    return {"m_Expanded": True, "m_Position": {"serializedVersion": "2", "x": x, "y": y, "width": w, "height": h}}

def node_common(t, name, x, y, slots, ver=0):
    return {"m_SGVersion": ver, "m_Type": t, "m_ObjectId": oid(), "m_Group": {"m_Id": ""}, "m_Name": name,
            "m_DrawState": draw(x, y), "m_Slots": [{"m_Id": s} for s in slots], "synonyms": [], "m_Precision": 0,
            "m_PreviewExpanded": False, "m_DismissedVersion": 0, "m_PreviewMode": 0,
            "m_CustomColors": {"m_SerializableColors": []}}

def v1slot(i, name, out, val=0.0, stage=3):
    return add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.Vector1MaterialSlot", "m_ObjectId": oid(), "m_Id": i,
                "m_DisplayName": name, "m_SlotType": 1 if out else 0, "m_Hidden": False, "m_ShaderOutputName": name,
                "m_StageCapability": stage, "m_Value": val, "m_DefaultValue": val, "m_Labels": []})

def vNslot(n, i, name, out, val=None, stage=3, outname=None):
    keys = "xyzw"[:n]
    val = val or [0.0] * n
    return add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.Vector%dMaterialSlot" % n, "m_ObjectId": oid(), "m_Id": i,
                "m_DisplayName": name, "m_SlotType": 1 if out else 0, "m_Hidden": False,
                "m_ShaderOutputName": outname or name, "m_StageCapability": stage,
                "m_Value": dict(zip(keys, val)), "m_DefaultValue": dict(zip(keys, [0.0] * n)), "m_Labels": []})

def tex_out_slot(name):
    return add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.Texture2DMaterialSlot", "m_ObjectId": oid(), "m_Id": 0,
                "m_DisplayName": name, "m_SlotType": 1, "m_Hidden": False, "m_ShaderOutputName": "Out",
                "m_StageCapability": 3, "m_BareResource": False})

def tex_in_slot(i, name):
    return add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.Texture2DInputMaterialSlot", "m_ObjectId": oid(), "m_Id": i,
                "m_DisplayName": name, "m_SlotType": 0, "m_Hidden": False, "m_ShaderOutputName": name,
                "m_StageCapability": 3, "m_BareResource": False,
                "m_Texture": {"m_SerializedTexture": "", "m_Guid": ""}, "m_DefaultType": 0})

def prop_base(t, ver, name, ref):
    return {"m_SGVersion": ver, "m_Type": t, "m_ObjectId": oid(), "m_Guid": {"m_GuidSerialized": str(uuid.uuid4())},
            "m_Name": name, "m_DefaultRefNameVersion": 1, "m_RefNameGeneratedByDisplayName": name,
            "m_DefaultReferenceName": ref, "m_OverrideReferenceName": "", "m_GeneratePropertyBlock": True,
            "m_UseCustomSlotLabel": False, "m_CustomSlotLabel": "", "m_DismissedVersion": 0, "m_Precision": 0,
            "overrideHLSLDeclaration": False, "hlslDeclarationOverride": 0, "m_Hidden": False,
            "m_PerRendererData": False, "m_customAttributes": []}

props = []
edges = []

def edge(on, os_, inn, is_):
    edges.append({"m_OutputSlot": {"m_Node": {"m_Id": on}, "m_SlotId": os_},
                  "m_InputSlot": {"m_Node": {"m_Id": inn}, "m_SlotId": is_}})

def prop_node(prop_id, slot, x, y):
    n = node_common("UnityEditor.ShaderGraph.PropertyNode", "Property", x, y, [slot])
    n["m_Property"] = {"m_Id": prop_id}
    return add(n)

# ── 속성 ──
p = prop_base("UnityEditor.ShaderGraph.Internal.Texture2DShaderProperty", 0, "MainTex", "_MainTex")
p.update({"m_Value": {"m_SerializedTexture": "", "m_Guid": ""}, "isMainTexture": True, "useTilingAndOffset": True,
          "useTexelSize": True, "m_Modifiable": True, "m_DefaultType": 0})
tex_prop = add(p); props.append(tex_prop)

p = prop_base("UnityEditor.ShaderGraph.Internal.ColorShaderProperty", 3, "TintColor", "_TintColor")
p.update({"m_Value": {"r": 0.5, "g": 0.5, "b": 0.5, "a": 0.5}, "isMainColor": False, "m_ColorMode": 1})
tint_prop = add(p); props.append(tint_prop)

float_defs = [("EdgeFade", "_EdgeFade", 0.08), ("BlackCut", "_BlackCut", 0.035), ("CoreBoost", "_CoreBoost", 0.5),
              ("ScanAmt", "_ScanAmt", 0.0), ("ScanFreq", "_ScanFreq", 5.0), ("ScanSpeed", "_ScanSpeed", 1.2)]
float_props = []
for name, ref, val in float_defs:
    p = prop_base("UnityEditor.ShaderGraph.Internal.Vector1ShaderProperty", 1, name, ref)
    p.update({"m_Value": val, "m_FloatType": 0, "m_RangeValues": {"x": 0.0, "y": 1.0}, "m_SliderType": 0,
              "m_SliderPower": 3.0, "m_EnumType": 0, "m_CSharpEnumString": "", "m_EnumNames": ["Default"],
              "m_EnumValues": [0]})
    pid = add(p); props.append(pid); float_props.append((name, pid))

# ── 입력 노드 ──
nodes = []
tex_node = prop_node(tex_prop, tex_out_slot("MainTex"), -900, 0); nodes.append(tex_node)
tint_node = prop_node(tint_prop, vNslot(4, 0, "TintColor", True, outname="Out"), -900, 60); nodes.append(tint_node)
float_nodes = []
for k, (name, pid) in enumerate(float_props):
    nid = prop_node(pid, v1slot(0, name, True), -900, 240 + 50 * k)
    # 속성 노드 출력 슬롯 이름은 "Out"
    objs[-2]["m_ShaderOutputName"] = "Out"
    nodes.append(nid); float_nodes.append(nid)

uv = node_common("UnityEditor.ShaderGraph.UVNode", "UV", -900, 120, [vNslot(4, 0, "Out", True)])
uv["synonyms"] = ["texcoords", "coords", "coordinates"]; uv["m_OutputChannel"] = 0
uv_node = add(uv); nodes.append(uv_node)

vc = node_common("UnityEditor.ShaderGraph.VertexColorNode", "Vertex Color", -900, 180, [vNslot(4, 0, "Out", True, [1, 1, 1, 1])])
vc_node = add(vc); nodes.append(vc_node)

tslots = [v1slot(i, n, True) for i, n in enumerate(["Time", "Sine Time", "Cosine Time", "Delta Time", "Smooth Delta"])]
time_node = add(node_common("UnityEditor.ShaderGraph.TimeNode", "Time", -900, 560, tslots)); nodes.append(time_node)

# ── Custom Function ──
body = r"""float4 t = SAMPLE_TEXTURE2D(Tex.tex, Tex.samplerstate, UV);
// 검은 바탕의 옅은 회색 안개를 잘라 낸다 (사각 판이 비쳐 보이던 원인)
float3 c = saturate((t.rgb - BlackCut) / max(1e-3, 1.0 - BlackCut));
float lum = max(c.r, max(c.g, c.b));
// 판 테두리를 부드럽게 0으로
float fadeW = max(EdgeFade, 1e-4);
float2 e = smoothstep(0.0, fadeW, UV) * smoothstep(0.0, fadeW, 1.0 - UV);
float edge = e.x * e.y;
// 위로 흐르는 스캔 줄 (u = 아래에서 위)
float band = pow(frac(UV.x * ScanFreq - TimeIn * ScanSpeed), 6.0);
float scan = 1.0 + ScanAmt * (band * 2.0 - 0.3);
float3 rgb = 2.0 * Tint.rgb * VCol.rgb * c;
// 흰 심: 가장 밝은 곳은 색을 빼고 흰색 쪽으로
float core = smoothstep(0.55, 1.0, lum) * CoreBoost;
rgb = lerp(rgb, max(rgb, lum.xxx * max(max(rgb.r, rgb.g), rgb.b)), saturate(core));
Color = rgb * scan * edge;
Alpha = saturate(2.0 * Tint.a * VCol.a * t.a);"""

cf_in = [tex_in_slot(0, "Tex"), vNslot(2, 1, "UV", False), vNslot(4, 2, "VCol", False, [1, 1, 1, 1]),
         vNslot(4, 3, "Tint", False, [0.5, 0.5, 0.5, 0.5]), v1slot(4, "TimeIn", False)]
for k, (name, _) in enumerate(float_props):
    cf_in.append(v1slot(5 + k, name, False))
cf_out_color = vNslot(3, 20, "Color", True)
cf_out_alpha = v1slot(21, "Alpha", True)
cf = node_common("UnityEditor.ShaderGraph.CustomFunctionNode", "HbVfx (Custom Function)", -500, 100,
                 cf_in + [cf_out_color, cf_out_alpha], ver=1)
cf.update({"synonyms": ["code", "HLSL"], "m_SourceType": 1, "m_FunctionName": "HbVfx", "m_FunctionSource": "",
           "m_FunctionSourceUsePragmas": True, "m_FunctionBody": body})
cf_node = add(cf); nodes.append(cf_node)

edge(tex_node, 0, cf_node, 0)
edge(uv_node, 0, cf_node, 1)
edge(vc_node, 0, cf_node, 2)
edge(tint_node, 0, cf_node, 3)
edge(time_node, 0, cf_node, 4)
for k, nid in enumerate(float_nodes):
    edge(nid, 0, cf_node, 5 + k)

# ── 출력 블록 ──
def block(desc, slot):
    n = node_common("UnityEditor.ShaderGraph.BlockNode", desc, 0, 0, [slot])
    n["m_DrawState"] = draw(0.0, 0.0, 0.0, 0.0)
    n["m_SerializedDescriptor"] = desc
    return add(n)

def space_slot(t, name):
    return add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.%sMaterialSlot" % t, "m_ObjectId": oid(), "m_Id": 0,
                "m_DisplayName": name, "m_SlotType": 0, "m_Hidden": False, "m_ShaderOutputName": name,
                "m_StageCapability": 1, "m_Value": {"x": 0.0, "y": 0.0, "z": 0.0},
                "m_DefaultValue": {"x": 0.0, "y": 0.0, "z": 0.0}, "m_Labels": [], "m_Space": 0})

vb = [block("VertexDescription.Position", space_slot("Position", "Position")),
      block("VertexDescription.Normal", space_slot("Normal", "Normal")),
      block("VertexDescription.Tangent", space_slot("Tangent", "Tangent"))]
base_slot = add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.ColorRGBMaterialSlot", "m_ObjectId": oid(), "m_Id": 0,
                 "m_DisplayName": "Base Color", "m_SlotType": 0, "m_Hidden": False, "m_ShaderOutputName": "BaseColor",
                 "m_StageCapability": 2, "m_Value": {"x": 0.0, "y": 0.0, "z": 0.0},
                 "m_DefaultValue": {"x": 0.0, "y": 0.0, "z": 0.0}, "m_Labels": [], "m_ColorMode": 0,
                 "m_DefaultColor": {"r": 0.0, "g": 0.0, "b": 0.0, "a": 1.0}})
fb_color = block("SurfaceDescription.BaseColor", base_slot)
fb_alpha = block("SurfaceDescription.Alpha", v1slot(0, "Alpha", False, 1.0, stage=2))
edge(cf_node, 20, fb_color, 0)
edge(cf_node, 21, fb_alpha, 0)

sub = add({"m_SGVersion": 0, "m_Type": "UnityEditor.Rendering.BuiltIn.ShaderGraph.BuiltInUnlitSubTarget", "m_ObjectId": oid()})
target = add({"m_SGVersion": 2, "m_Type": "UnityEditor.Rendering.BuiltIn.ShaderGraph.BuiltInTarget", "m_ObjectId": oid(),
              "m_Datas": [], "m_ActiveSubTarget": {"m_Id": sub}, "m_AllowMaterialOverride": False,
              "m_SurfaceType": 1,      # Transparent
              "m_ZWriteControl": 2,    # ForceDisabled
              "m_ZTestMode": 4,        # LEqual
              "m_AlphaMode": 2,        # Additive (SrcAlpha One)
              "m_RenderFace": 0,       # Both
              "m_AlphaClip": False, "m_CustomEditorGUI": ""})
cat = add({"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.CategoryData", "m_ObjectId": oid(), "m_Name": "",
           "m_ChildObjectList": [{"m_Id": p} for p in props]})

graph = {"m_SGVersion": 3, "m_Type": "UnityEditor.ShaderGraph.GraphData", "m_ObjectId": oid(),
         "m_Properties": [{"m_Id": p} for p in props], "m_Keywords": [], "m_Dropdowns": [],
         "m_CategoryData": [{"m_Id": cat}],
         "m_Nodes": [{"m_Id": n} for n in vb + [fb_color, fb_alpha] + nodes],
         "m_GroupDatas": [], "m_StickyNoteDatas": [], "m_Edges": edges,
         "m_VertexContext": {"m_Position": {"x": 0.0, "y": 0.0}, "m_Blocks": [{"m_Id": b} for b in vb]},
         "m_FragmentContext": {"m_Position": {"x": 0.0, "y": 200.0}, "m_Blocks": [{"m_Id": fb_color}, {"m_Id": fb_alpha}]},
         "m_PreviewData": {"serializedMesh": {"m_SerializedMesh": "{\"mesh\":{\"instanceID\":0}}", "m_Guid": ""},
                           "preventRotation": False},
         "m_Path": "Homebound", "m_GraphPrecision": 1, "m_PreviewMode": 2, "m_OutputNode": {"m_Id": ""},
         "m_SubDatas": [], "m_ActiveTargets": [{"m_Id": target}]}

with open(OUT, "w", encoding="utf-8", newline="\n") as f:
    f.write(json.dumps(graph, indent=4))
    for o in objs:
        f.write("\n\n" + json.dumps(o, indent=4, ensure_ascii=False))
    f.write("\n")
print("wrote", os.path.abspath(OUT), len(objs) + 1, "objects")
