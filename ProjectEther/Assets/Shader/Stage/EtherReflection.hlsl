#ifndef ETHER_REFLECTION_INCLUDED
#define ETHER_REFLECTION_INCLUDED

#include "Upstream/RectAreaLight.hlsl"

float4 _DeckLeft;
float4 _DeckRight;
float4 _DeckDrive;

// 用世界坐标固定地平面。只在近处显出镶线，导数抗锯齿避免远端条纹在头动时跳动。
float EtherLine(float d, float halfWidth, float pixel)
{
    return saturate(0.5 + (halfWidth - abs(d)) / max(0.0001, pixel))
        * saturate(2.0 * halfWidth / max(halfWidth, pixel));
}

float3 EtherDeck(float2 p)
{
    float r = length(p);
    float2 q = float2(abs(p.x),p.y);
    float3 side = lerp(_DeckLeft.rgb, _DeckRight.rgb, smoothstep(-1.2, 1.2, p.x));
    float edge = 1.0 - smoothstep(5.0, 48.0, r);
    float3 base = lerp(float3(.0012,.0015,.0042),float3(.0027,.0034,.007),edge);
    float2 pixel = max(fwidth(p),.0001);
    float dr = max(fwidth(r),.0001);
    float fade = 1.0 - smoothstep(4.0, 28.0, r);
    // 前沿两条连续光缝与侧台同向。主光固定，窄反光只随音乐轻微起落。
    float lane = q.x - 1.21 - .169 * q.y;
    float wide = pixel.x + .169 * pixel.y;
    float lead = smoothstep(.25, 2.25, q.y) * fade;
    float track = EtherLine(lane, .006,wide) * .72 + EtherLine(lane-.086,.003,wide)*.29;
    float glaze = rcp(1.0 + 37.0 * lane * lane);
    float edgeLight = (track * .068 + glaze * .0036) * lead * _DeckDrive.x;
    // 分区留缝由一张表面完成，没有第二张同高度的网格。
    float2 seam = (frac(p * .5 + .5)-.5)*2;
    float joint = max(EtherLine(seam.x,.004,pixel.x),EtherLine(seam.y,.004,pixel.y));
    float radial = EtherLine(r - 1.54, .005, dr) + .35*EtherLine(r-1.61,.004,dr);
    float collar = smoothstep(.1,.35,q.x)*smoothstep(.05,.22,abs(q.y));
    float core = radial*collar*.036 + .004*joint*fade*smoothstep(1.62,2.1,r);
    float wash = rcp(1.0 + 12.0*(q.x-2.9-.268*q.y)*(q.x-2.9-.268*q.y));
    return base + side*(core + edgeLight + wash * lead * .008 * _DeckDrive.y);
}

// 对最终合成画面只读采样。着色器图传入当前观察方向，左右眼不共用相机坐标。
void EtherReflection_float(float3 PointWS, float3 NormalWS, float3 ViewWS, out float3 Radiance)
{
    Radiance = EtherDeck(PointWS.xz);
#if !defined(SHADERGRAPH_PREVIEW)
    if (_VAL_Valid < 0.5 || _VAL_Intensity <= 0 || PointWS.z < 0.4 || abs(PointWS.x)>7.5)
        return;

    float3 n = normalize(NormalWS);
    float3 v = normalize(ViewWS);
    float3 a = _VAL_Positions[0].xyz;
    float3 b = _VAL_Positions[1].xyz;
    float3 c = _VAL_Positions[2].xyz;
    float3 d = _VAL_Positions[3].xyz;
    // 衰减只作用于反光。边缘按光源平面距离计算，观察位置变化时不会跟着屏幕游移。
    float3 r = reflect(-v, n);
    float3 axis = cross(b - a, d - a);
    float denom = dot(axis, r);
    if (abs(denom) < 1e-5)
        return;
    float travel = dot(axis, a - PointWS) / denom;
    // 幕布向下延伸到地平面以下。避开光源与地面的交线，防止近零距离的高光尖峰。
    if (travel <= 0.15)
        return;
    float3 hit = PointWS + r * travel;
    float2 uv = mul(_VAL_CookieWorldToUV, float4(hit, 1)).xy;
    float2 distanceToEdge = min(uv, 1 - uv);
    float2 edge = smoothstep(float2(0,0), float2(0.22,0.20), distanceToEdge);
    float fade = edge.x * edge.y * smoothstep(0.0, 0.74, 1.0 - uv.y)
        * smoothstep(0.215, 0.445, uv.y);
#if defined(UNITY_PLATFORM_ANDROID)
    // 保留地面底色和镶线。反光权重为零时无需计算高光和采样幕布。
    if (fade == 0.0) return;
#endif
    float3 f0 = lerp(0.04, 0.015, 0.70);
    float3 reflection = VAL_SpecularContribution(n, v, PointWS, 0.235, f0,
        a, b, c, d, (_VAL_Intensity * fade).xxx, false, true);
    Radiance += reflection / (1.0 + 4.0 * max(reflection.r, max(reflection.g, reflection.b)));
#endif
}

#endif
