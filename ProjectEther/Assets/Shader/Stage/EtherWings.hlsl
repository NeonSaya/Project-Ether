#ifndef ETHER_WINGS_INCLUDED
#define ETHER_WINGS_INCLUDED

TEXTURE2D(_WingPalette);
SAMPLER(sampler_WingPalette);
float4 _WingCue;
float4 _WingTimbre;
float4 _WingSpread;

// 每个灯端的最大位移和音色权重在建网格时确定。只在物体空间展开，两眼共用同一套灯位。
void EtherWingPosition_float(float3 PointOS, float4 Travel, out float3 Moved)
{
    float amount = dot(_WingSpread.xyz, float3(Travel.z, 1.0 - Travel.z - Travel.w, Travel.w));
    Moved = PointOS + float3(Travel.xy * saturate(amount), 0.0);
}

// 同一条灯有连续的暗芯、行进中的亮峰和外沿散射。纵坐标属于真实灯条，不随相机移动。
void EtherWings_float(float4 Rail, out float3 Radiance)
{
    Radiance = 0.0;
#if !defined(SHADERGRAPH_PREVIEW)
    float3 tint = SAMPLE_TEXTURE2D(_WingPalette, sampler_WingPalette, float2(Rail.x, _WingTimbre.w)).rgb;
    float side = step(.5,Rail.x);
    float bank = frac(2.0 * Rail.x);
    float zone = frac((bank*64.0-8.0)/12.0);
    float pan = _WingCue.w - .5;
    float t = Rail.z;
    float spread = abs(Rail.w);
    // 细芯横跨不足一个像素时按投影足迹滤波，避免头部微动或灯列舒展时明灭。
    // 三次核的截面积为 32/35，乘 35/36 后与原二次尖峰的 8/9 一致。
    float2 gradient = float2(ddx(Rail.w), ddy(Rail.w));
    float scale = rsqrt(1.0 + .54 * dot(gradient, gradient));
    float radius = spread * scale;
    float core = saturate(1.0 - radius * radius);
    float beam = core * core * core * scale * (35.0 / 36.0);
    float glow = saturate(1.0 - spread / 5.3);
    float taper = smoothstep(.0,.105,t) * (1.0 - smoothstep(.83,1.0,t));
    float edge = taper * Rail.y * (beam + .13*glow*glow);
    float theme = _WingCue.y;
    float reply = smoothstep(.1,.82,_WingCue.z);
    float wave = (zone-.5)*(.18+.22*_WingTimbre.y) + (side-.5)*.073;
    float focus = lerp(.32,.19,theme) + .48*reply + pan*(.24+.12*_WingTimbre.x) + wave;
    float dist = abs(focus-t);
    float crest = 1.0 - smoothstep(.01,.26+.10*_WingTimbre.z,dist);
    float tip = 1.0 - smoothstep(.0,.049,dist);
    // 保留间隔暗位，波峰经过才泛出银白。重现段把高光交给远端的一组。
    float open = .5 + .5*cos(6.2831853*(zone*.94 - pan*.72 + side*.043 + reply*.46));
    float gate = .34 + .66 * open;
    float peak = gate * (crest * (1.32 + theme*.8 + reply*.8) + tip*1.1);
    float base = .24 + gate*.50 + .20*(1.0 - theme);
    float3 silver = lerp(tint,max(tint.r,max(tint.g,tint.b)).xxx,.38*tip+.15*reply);
    Radiance = _WingCue.x * edge * (base*tint + peak*silver);
#endif
}
#endif
