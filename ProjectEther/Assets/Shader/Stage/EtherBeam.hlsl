#ifndef ETHER_BEAM_INCLUDED
#define ETHER_BEAM_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/VolumeRendering.hlsl"

// 有限圆锥内的局部单次散射。三个积分位置随视线移动，密度和光源始终固定在灯具坐标系里。
float EtherBeamDensity(float3 p, float3 axis, float invLength, float2 radii, float wave)
{
    float z = dot(p, axis);
    float t = saturate(z * invLength);
    float width = lerp(radii.x, radii.y, t);
    float3 q = p - axis * z;
    float r2 = dot(q,q) / max(1e-6, width * width);
    float edge = saturate(1.0 - r2);
    // 灯口稍密，远端自然消散。细光芯由同轴几何单独绘制。
    float mist = smoothstep(0.0,.035,t) * (1.0 - smoothstep(.48,1.0,t));
    float ripple = 1.0 + .095 * sin(z * 2.7 - wave + q.x * 5.0) + .055 * sin(z * 5.1 - wave * .64 + q.y * 4.0);
    return edge * edge * mist * ripple / (width * (1.0 + 2.4*t + 2.1*t*t));
}

void EtherBeam_float(float3 PointOS, float3 ViewOS, float4 Origin, float4 End, float4 Light, out float3 Radiance)
{
    Radiance = 0;
#if !defined(SHADERGRAPH_PREVIEW)
    float3 segment = End.xyz - Origin.xyz;
    float invLength = rsqrt(max(dot(segment,segment),.0001));
    float3 axis = segment * invLength;
    float3 ray = -normalize(ViewOS);
    float3 p = PointOS - Origin.xyz;
    float z = dot(p,axis);
    float mu = dot(ray,axis);
    float3 transverse = p - axis*z;
    float3 stepXY = ray - axis*mu;
    float slope = (End.w - Origin.w)*invLength;
    float width = Origin.w + slope*z;

    // 视线与锥壁的两个交点，再按灯口与接收面截断。包络网格只负责限定像素和深度测试。
    float a = dot(stepXY,stepXY) - (slope*mu)*(slope*mu);
    float b = dot(transverse,stepXY) - width*slope*mu;
    float c = dot(transverse,transverse) - width*width;
    float disc = b*b - a*c;
    if (disc <= 0 || a < .0001) return;
    float root = sqrt(disc);
    float entry = (-b-root)/a;
    float exitPoint = (-b+root)/a;
    float invMu = (mu<0?-1.0:1.0) / max(abs(mu),.00001);
    float2 cap = float2(-z,rcp(invLength)-z)*invMu;
    entry = max(entry,min(cap.x,cap.y));
    exitPoint = min(exitPoint,max(cap.x,cap.y));
    if (exitPoint <= entry) return;

    float halfSpan = .5 * (exitPoint - entry);
    float3 middle = p + .5 * (entry + exitPoint) * ray;
    float3 offset = .77459667 * halfSpan * ray;
    float2 radii = float2(Origin.w,End.w);
    float opticalDepth = halfSpan * (
        .55555556 * (EtherBeamDensity(middle - offset,axis,invLength,radii,Light.a)
                   + EtherBeamDensity(middle + offset,axis,invLength,radii,Light.a))
        + .88888889 * EtherBeamDensity(middle,axis,invLength,radii,Light.a));
    float phase = CornetteShanksPhaseFunction(.18,clamp(-mu,-1.0,1.0));
    Radiance = Light.rgb * (phase * 2.35 * (1.0 - TransmittanceFromOpticalDepth(max(0.0,opticalDepth))));
#endif
}
#endif
