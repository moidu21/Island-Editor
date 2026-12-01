// Derived from HelixToolkit 3.1.2 (MIT). See HelixToolkit-LICENSE.txt.
#ifndef PSMESHBLINNPHONG_HLSL
#define PSMESHBLINNPHONG_HLSL

#define CLIPPLANE
#define MESH

#ifndef COMMON_HLSL
#define COMMON_HLSL
#ifndef CBUFFERS_HLSL
#define CBUFFERS_HLSL
#pragma pack_matrix( row_major )
#ifndef DATASTRUCTS_FX
#define DATASTRUCTS_FX
#pragma pack_matrix( row_major )
//--------------------------------------------------------------------------------------
// VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
#define LIGHTS 8
//--------------------------------------------------------------------------------------
// Light Buffer
//--------------------------------------------------------------------------------------
struct LightStruct
{
    int iLightType; //4
    float3 paddingL;
	// the light direction is here the vector which looks towards the light
    float4 vLightDir; //8
    float4 vLightPos; //12
    float4 vLightAtt; //16
    float4 vLightSpot; //(outer angle , inner angle, falloff, free), 20
    float4 vLightColor; //24
    matrix mLightView; //40
    matrix mLightProj; //56
};

struct VSSkinnedInput
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
    int4 bones : BONEIDS;
    float4 boneWeights : BONEWEIGHTS;
};

struct VSSkinnedOutput
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
};

struct VSInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
    float4 c : COLOR;
	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;
};

struct VSInputBatched
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
    float2 t : TEXCOORD;
    float4 c : COLOR; // if batched x: diffuse, y: emissive, z: specular, w: reflect; PBR : albedo
    float4 c1 : COLOR1; // if batched x: ambient, y: specular shininess, z: diffuse alpha; PBR : AO, Roughtness, Metallic
};

struct VSBoneSkinInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;

	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;

	int4 bones : BONEIDS;
	float4 boneWeights : BONEWEIGHTS;

};

//--------------------------------------------------------------------------------------
// VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
struct VSInstancingInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;

	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;

	float4 diffuseC : COLOR1;
	float4 emissiveC : COLOR2;
	float2 tOffset : TEXCOORD5;
};

//--------------------------------------------------------------------------------------
struct PSInput
{
	float4 p : SV_POSITION;
    float4 vEye : POSITION0;
    float3 n : NORMAL; // normal
    float4 wp : POSITION1;
	float4 sp : TEXCOORD1;
	float2 t : TEXCOORD0; // tex coord	
	float3 t1 : TANGENT; // tangent
	float3 t2 : BINORMAL; // bi-tangent	
	float4 c : COLOR; // solid color (for debug)
    float4 c2 : COLOR1; //vMaterialEmissive
    float4 cDiffuse : COLOR2; //vMaterialDiffuse
};

struct PSPlaneGridInput
{
    float4 p : SV_POSITION;
    float2 uv : POSITION0;
    float3 wp : POSITION1;
    float4 sp : POSITION2;
};

struct PSWireframeInput
{
    float4 p : SV_POSITION;
    float z : POSITION0;
};

struct PSInputClip
{
    float4 p : SV_POSITION;
    float4 vEye : POSITION0;
    float3 n : NORMAL; // normal
    float4 wp : POSITION1;
    float4 sp : TEXCOORD1;
    float2 t : TEXCOORD0; // tex coord	
    float3 t1 : TANGENT; // tangent
    float3 t2 : BINORMAL; // bi-tangent	
    float4 c : COLOR; // solid color (for debug)
    float4 c2 : COLOR1; //vMaterialEmissive + vMaterialAmbient * vLightAmbient
    float4 cDiffuse : COLOR2; //vMaterialDiffuse
    float4 clipPlane : SV_ClipDistance0;
    float4 clipPlane5To8 : SV_ClipDistance1;
};

struct PSInputXRay
{
	float4 p : SV_POSITION;
	float4 vEye : POSITION0;
	float3 n : NORMAL; // normal
};

struct PSShadow
{
    float4 p : SV_POSITION;
};


struct PSOITOutput
{
    float4 color : SV_Target0;
    float4 alpha : SV_Target1;
};
//--------------------------------------------------------------------------------------
// CUBE-MAP funcs
//--------------------------------------------------------------------------------------
struct PSInputCube
{
	float4 p : SV_POSITION;
	float3 t : TEXCOORD;
	float4 c : COLOR;
};

//--------------------------------------------------------------------------------------
// Billboard VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
//struct VSInputBT
//{
//	float4 p : POSITION;
//    float4 foreground : COLOR;
//    float4 background : COLOR1;
//	float4 t : TEXCOORD0; // t.xy = texture coords, t.zw = offset in pixels.
//	float4 mr0 : TEXCOORD1;
//	float4 mr1 : TEXCOORD2;
//	float4 mr2 : TEXCOORD3;
//	float4 mr3 : TEXCOORD4;
//};

struct VSInputBT
{
    float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
    float4 mr0 : TEXCOORD6;
    float4 mr1 : TEXCOORD7;
    float4 mr2 : TEXCOORD8;
    float4 mr3 : TEXCOORD9;
};

struct GSInputBT
{
    float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
};

struct VSInputBTInstancing
{
	float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
    float4 mr0 : TEXCOORD6;
    float4 mr1 : TEXCOORD7;
    float4 mr2 : TEXCOORD8;
    float4 mr3 : TEXCOORD9;

	float4 diffuseC : COLOR2;
	float2 tScale : TEXCOORD10;
	float2 tOffset : TEXCOORD11;
};

struct PSInputBT
{
	float4 p : SV_POSITION;
	float4 foreground : COLOR;
    float4 background : COLOR1;
    noperspective
	float2 t : TEXCOORD;
    float4 vEye : POSITION0;
};

//--------------------------------------------------------------------------------------
// Point Or Line VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
struct VSInputPS
{
	float4 p : POSITION;
	float4 c : COLOR;
	float4 mr0 : TEXCOORD0;
	float4 mr1 : TEXCOORD1;
	float4 mr2 : TEXCOORD2;
	float4 mr3 : TEXCOORD3;
};

struct GSInputPS
{
    float4 p : SV_POSITION;
    float4 wp : POSITION0;
	float4 c : COLOR;
    float4 vEye : POSITION1;
};

struct PSInputPS
{
	float4 p : SV_POSITION;
    float4 vEye : POSITION0;
	float4 c : COLOR;   
    float3 tex : TEXCOORD0;
    noperspective
    float3 t : TEXCOORD1;
};

//--------------------------------------------------------------------------------------
// SHADER STRUCTURES
//--------------------------------------------------------------------------------------
struct HSConstantDataOutput
{
	float Edges[3] : SV_TessFactor;
	float Inside : SV_InsideTessFactor;
	float Sign : SIGN;
   
	float3 f3B210 : POSITION3;
	float3 f3B120 : POSITION4;
	float3 f3B021 : POSITION5;
	float3 f3B012 : POSITION6;
	float3 f3B102 : POSITION7;
	float3 f3B201 : POSITION8;
	float3 f3B111 : CENTER;
};

//--------------------------------------------------------------------------------------
struct HSConstantDataOutputQuads
{
	float Edges[4] : SV_TessFactor;
	float Inside[2] : SV_InsideTessFactor;
	float Sign : SIGN;
	float3 vEdgePos[8] : EDGEPOS;
	float3 vInteriorPos[4] : INTERIORPOS;
};

//--------------------------------------------------------------------------------------
struct HSInput
{
	float3 p : POSITION;
	float2 t : TEXCOORD0;
	float3 n : TEXCOORD1;
	float3 t1 : TEXCOORD2;
	float3 t2 : TEXCOORD3;
	float4 c : COLOR;
    float4 c2 : COLOR1;
    float tessF : TESS;
};

//--------------------------------------------------------------------------------------
struct VSIn
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;
};

//
struct PSInputScreenQuad
{
    float4 p : POSITION;
    float4 c : COLOR;
};

//----------------Particle---------------------
struct Particle
{
    float3 position;
    float initEnergy;
    float3 velocity;
    float energy;
    float4 color;
    float3 initAccelleration;
    float dissipRate;
    uint2 TexColRow;
};

//--------------------------------------------------------------------------------
// Inter-stage structures
//--------------------------------------------------------------------------------
struct ParticleVS_INPUT
{
    float4 mr0 : TEXCOORD1;
    float4 mr1 : TEXCOORD2;
    float4 mr2 : TEXCOORD3;
    float4 mr3 : TEXCOORD4;
};
//--------------------------------------------------------------------------------
struct ParticleGS_INPUT
{
    float3 position : Position;
    float energy : Energy;
    float4 color : COLOR0;
    float initEnergy : Energy1;
    uint2 texColRow : TexOff;
};
//--------------------------------------------------------------------------------
struct ParticlePS_INPUT
{
    float4 position : SV_Position;    
	float4 color : COLOR0;
    noperspective
    float2 texcoords : TEXCOORD0;
    float opacity : OPACITY0;
    float z : Position0;
};

struct ScreenDupVS_INPUT
{
    float4 Pos : SV_POSITION;
    noperspective
    float2 Tex : TEXCOORD0;
};

struct MeshOutlinePS_INPUT
{
    float4 Pos : SV_POSITION;
    noperspective
    float2 Tex : TEXCOORD0;
};

struct SpriteVS_INPUT
{
    float2 Pos : POSITION;
    float2 UV : TEXCOORD0;
    float4 Color : COLOR0;
};

struct SpritePS_INPUT
{
    float4 Pos : SV_POSITION;
    float4 Color : COLOR0;
    float2 UV : TEXCOORD0;   
};

struct VolumePS_INPUT
{
    float4 pos : SV_POSITION;
    float4 wp : POSITION0;
};
#endif


///------------------Constant Buffers-----------------------
//--------------------------------------------------------------------------------------
// Perframe Buffers
//--------------------------------------------------------------------------------------
cbuffer cbTransforms : register(b0)
{
    float4x4 mView;
    float4x4 mProjection;
    float4x4 mViewProjection;
	// camera frustum: 
	// [fov,asepct-ratio,near,far]
    float4 vFrustum;
	// viewport:
	// [w,h,1/w,1/h]
    float4 vViewport;
    // [x, y, w, h]
    float4 vResolution;
	// camera position
    float3 vEyePos;
    bool SSAOEnabled;
    float SSAOBias;
    float SSAOIntensity;
    float TimeStamp; // by seconds
    bool IsPerspective;
    float OITPower;
    float OITSlope;
    int OITWeightMode;
    float DpiScale;
};

#if defined(MESHSIMPLE)
cbuffer cbMeshSimple : register(b1)
{
// Common Parameters
    float4x4 mWorld;
    bool bHasInstances = false;
    float3 padding1;
};
#endif

#if defined(MESH)
//Per model shares between Phong material and PBR material
cbuffer cbMesh : register(b1) 
{
// Common Parameters
    float4x4 mWorld;
    bool bInvertNormal = false;
    bool bHasInstances = false;
    bool bHasInstanceParams = false;
    bool bHasBones = false;
    float4 vParams = float4(0, 0, 0, 0); //Shared with models
    float4 vColor = float4(1, 1, 1, 1); //Shared with models
    float4 wireframeColor;
    bool3 bParams; // Shared with models for enable/disable features
    bool bBatched = false;

// Material Parameters changable
	float minTessDistance = 1;
	float maxTessDistance = 100;
	float minTessFactor = 4;
	float maxTessFactor = 1;

    float4 vMaterialDiffuse = 0.5f; //Kd := surface material's diffuse coefficient
    float4 vMaterialAmbient = 0.25f; //Ka := surface material's ambient coefficient.
    float4 vMaterialEmissive = 0.0f; //Ke := surface material's emissive coefficient
#if !defined(PBR)
    float4 vMaterialSpecular = 0.0f; //Ks := surface material's specular coefficient. If using PBR, vMaterialReflect = float4(ConstantAO, ConstantRoughness, ConstantMetallic, ConstantReflectance);
    float4 vMaterialReflect = 0.0f; //Kr := surface material's reflectivity coefficient. If using PBR, vMaterialSpecular = float4(ClearCoat, ClearCoatRoughness, 0, 0)
#endif
#if defined(PBR)
    float ConstantAO;
    float ConstantRoughness;
    float ConstantMetallic;
    float ConstantReflectance;
    float ClearCoat;
    float ClearCoatRoughness;
    float padding1;
    bool bHasAOMap;
#endif
    bool bHasDiffuseMap = false;
    bool bHasNormalMap = false;
    bool bHasCubeMap = false;
    bool bRenderShadowMap = false;
    bool bHasEmissiveMap = false;
#if !defined(PBR)
    bool bHasAlphaMap = false; // If using PBR, this is used as HasRMAMap.
    bool bHasSpecularMap;    
#endif
#if defined(PBR)
    bool bHasRMMap;    
    bool bHasIrradianceMap; 
#endif
    bool bAutoTengent;
    bool bHasDisplacementMap = false;
    bool bRenderPBR = false;  
    bool bRenderFlat = false; //Enable flat normal rendering
    float sMaterialShininess = 1.0f; //Ps := surface material's shininess

    float4 displacementMapScaleMask = float4(0, 0, 0, 1);
    float4 uvTransformR1;
    float4 uvTransformR2;
    float vertColorBlending;
    float3 padding4;
};
#endif

#if defined(SCREENDUPLICATION)
    cbuffer cbScreenClone : register(b9)
    {
        float4 VertCoord[4];
        float4 TextureCoord[4];
        float4 CursorVertCoord[4];
    };
#endif
#if defined(SCREENQUAD)
    cbuffer cbScreenQuad : register(b9)
    {
        float4x4 mWorld;
        float4 VertCoord[4];
        float4 TextureCoord[4];
    };
#endif
cbuffer cbLights : register(b3)
{
    LightStruct Lights[LIGHTS];
    float4 vLightAmbient = float4(0.2f, 0.2f, 0.2f, 1.0f);
    int NumLights;
    bool bHasEnvironmentMap;
    int NumEnvironmentMapMipLevels;
    float padding;
};

#if defined(POINTLINE) // model for line, point and billboard
//Per model
cbuffer cbPointLineModel : register(b4)
{
    float4x4 mWorld;
    bool bHasInstances = false;
    bool bHasInstanceParams = false;
	float2 padding1;
    float4 pfParams = float4(0, 0, 0, 0); //Shared with line, points and billboard
    float4 pColor = float4(1, 1, 1, 1); //Shared with line, points and billboard
    bool fixedSize;
	bool3 pbParams;
    bool enableDistanceFading;
    float fadeNearDistance;
    float fadeFarDistance;
    bool bHasTexture = false;
    float pTextureScale = 1;
    float pAlphaThreshold = 0;
    bool pEnableBlending = 0;
    float pBlendingFactor = 0;
};
#endif
#if defined(VOLUME) // model for line, point and billboard
//Per model
cbuffer cbVolumeModel : register(b4)
{
    float4x4 mWorld;
    float4x4 mWorldInv;
    float4 pColor;
    float stepSize;
    uint iterationOffset;
    bool enablePlaneAlignment;
    uint maxIterations;
    bool bHasGradientMapX;
    float isoValue;
    float baseSampleDist = .5f;
    float actualSampleDist = .5f;
};
#endif
#if defined(PARTICLE) // model for line, point and billboard
//Per model
cbuffer cbParticleModel : register(b4)
{
    float4x4 mWorld;
    bool bHasInstances = false;
    bool bHasInstanceParams = false;
    bool bHasTexture = false;
	float padding1;
};
#endif
#if defined(PLANEGRID) 
cbuffer cbPlaneGridModel : register(b4)
{
    float4x4 mWorld;
    float gridSpacing; 
    float gridThickness;
    float fadingFactor;
    float planeD;
    float4 pColor;
    float4 gColor;
    bool hasShadowMap;
    int axis;
    int type;
    float padding3;
};
#endif
cbuffer cbShadow : register(b5)
{
    float2 vShadowMapSize;
    bool bHasShadowMap;
    float paddingShadow0;
    float4 vShadowMapInfo;
    float4x4 vLightView;
    float4x4 vLightProjection;
};
#if defined(CLIPPLANE)
cbuffer cbClipping : register(b6)
{
    bool4 EnableCrossPlane;
    bool4 EnableCrossPlane5To8;
    float4 CrossSectionColors;
    int CuttingOperation;
    float3 paddingClipping;
    float4 CrossPlane1Params;
    float4 CrossPlane2Params;
    float4 CrossPlane3Params;
    float4 CrossPlane4Params;
    float4 CrossPlane5Params;
    float4 CrossPlane6Params;
    float4 CrossPlane7Params;
    float4 CrossPlane8Params;
}
#endif

#if defined(BORDEREFFECTS)

cbuffer cbBorderEffect : register(b6)
{
    float4 Color;
    float4x4 Param;
    float viewportScale; // Used to handle if using lower resolution render target for bluring. Scale = Full Res / Low Res;
    float3 padding9;
};
#endif

#if defined(PARTICLE)
cbuffer cbParticleFrame : register(b7)
{
    uint NumParticles;
    float3 ExtraAccelation;

    float TimeFactors;
    float3 DomainBoundsMax;

    float3 DomainBoundsMin;
    uint CumulateAtBound;

    float3 ConsumerLocation;
    float ConsumerGravity;

    float ConsumerRadius;
    float3 RandomVector;

    uint RandomSeed;
    uint NumTexCol;
    uint NumTexRow;
    bool AnimateByEnergyLevel;
    float2 ParticleSize;
    float Turbulance;
    float pad0;
};

cbuffer cbParticleCreateParameters : register(b8)
{
    float3 EmitterLocation;
    float InitialEnergy;

    float EmitterRadius;
    float2 pad2;
    float InitialVelocity;

    float4 ParticleBlendColor;

    float EnergyDissipationRate; //Energy dissipation rate per second
    float3 InitialAcceleration;
};
#endif

#if defined(SSAO)
static const uint SSAOKernalSize = 32;
cbuffer cbSSAO : register(b1)
{
    float4 kernel[SSAOKernalSize];
    float2 noiseScale;
    int texScale; // Used when viewport size does not match texture size
    float radius;    
    float4x4 invProjection;
}
#endif

cbuffer cbMorphTarget : register(b9)
{
	int mtCount; //Number of targets
	int mtPitch; //Pitch between targets for deltas buffer
}

///------------------Textures---------------------
Texture2D texDiffuseMap : register(t0);
Texture2D<float3> texNormalMap : register(t1);

#if !defined(PBR)
Texture2D<uint2> texAlphaMap : register(t2);
Texture2D texSpecularMap : register(t3);
Texture2D<float3> texEmissiveMap : register(t5);
#endif
#if defined(PBR)
Texture2D<float3> texRMMap    : register(t2);
Texture2D<float> texAOMap : register(t3);
Texture2D<float3> texEmissiveMap : register(t5);
TextureCube<float3> texIrradianceMap : register(t21);
#endif
Texture2D<float3> texDisplacementMap : register(t4);
TextureCube<float3> texCubeMap : register(t20); // Radiance Map

Texture2D<float> texShadowMap : register(t30);

Texture2D texSSAOMap : register(t31);

#if defined(SSAO)
Texture2D<float3> texSSAONoise : register(t32);
Texture2D<float> texSSAODepth : register(t33);
#endif

Texture2D texParticle : register(t0);
StructuredBuffer<Particle> SimulationState : register(t0);
Texture2D billboardTexture : register(t0);; // billboard text image

Texture2D texOITColor : register(t10);
Texture2D texOITAlpha : register(t11);

Texture1D texColorStripe1DX : register(t12);
Texture1D texColorStripe1DY : register(t13);

StructuredBuffer<matrix> skinMatrices : register(t40);

StructuredBuffer<float> morphTargetWeights : register(t60);
StructuredBuffer<float3> morphTargetDeltas : register(t61);
StructuredBuffer<int> morphTargetOffsets : register(t62);

Texture2D texSprite : register(t50);

Texture3D texVolume : register(t0);
Texture2D texVolumeFront : register(t1);
Texture2D texVolumeBack : register(t2);
///------------------Samplers-------------------
SamplerState samplerSurface : register(s0);
SamplerState samplerIBL : register(s1);

SamplerState samplerDisplace : register(s3);

SamplerState samplerCube : register(s4);

SamplerComparisonState samplerShadow : register(s5);

SamplerState samplerParticle : register(s6);

SamplerState samplerBillboard : register(s7);

SamplerState samplerSprite : register(s8);

SamplerState samplerVolume : register(s9);

#if defined(SSAO)
SamplerState samplerNoise : register(s1);
#endif
///---------------------UAV-----------------------------

ConsumeStructuredBuffer<Particle> CurrentSimulationState : register(u0);
AppendStructuredBuffer<Particle> NewSimulationState : register(u1);


#endif

#pragma pack_matrix( row_major )


//--------------------------------------------------------------------------------------
// GLOBAL FUNCTIONS
//--------------------------------------------------------------------------------------

//--------------------------------------------------------------------------------------
// From projection frame to window pixel pos.
//--------------------------------------------------------------------------------------
float2 projToWindow(in float4 pos)
{
    return float2(vViewport.x * 0.5 * (1.0 + (pos.x / pos.w)),
                  vViewport.y * 0.5 * (1.0 - (pos.y / pos.w)));
}

//--------------------------------------------------------------------------------------
// From window pixel pos to projection frame at the specified z (view frame). 
//--------------------------------------------------------------------------------------
float4 windowToProj(in float2 pos, in float z, in float w)
{
    return float4(((pos.x * 2.0 * vViewport.z) - 1.0) * w,
                  ((pos.y * 2.0 * vViewport.w) - 1.0) * -w,
                  z, w);
}

//--------------------------------------------------------------------------------------
// From window pixel pos to normalized device coordinates.
//--------------------------------------------------------------------------------------
float2 windowToNdc(in float2 pos)
{
    return float2((pos.x * vViewport.z) * 2.0, (pos.y * vViewport.w) * 2.0);
}

float whengt(float l, float cmp)
{
    return max(sign(l - cmp), 0.0);
}

float whenlt(float l, float cmp)
{
    return max(sign(cmp - l), 0.0);
}

float whenge(float l, float cmp)
{
    return 1.0 - whenlt(l, cmp);
}

float whenle(float l, float cmp)
{
    return 1.0 - whengt(l, cmp);
}

float when_eq(float x, float y)
{
    return 1.0 - abs(sign(x - y));
}

float when_neq(float x, float y)
{
    return abs(sign(x - y));
}

float3 whengt(float3 l, float3 cmp)
{
    return max(sign(l - cmp), 0.0);
}

float3 whenlt(float3 l, float3 cmp)
{
    return max(sign(cmp - l), 0.0);
}

float3 whenge(float3 l, float3 cmp)
{
    return 1.0 - whenlt(l, cmp);
}

float3 when_neq(float3 x, float3 y)
{
    return abs(sign(x - y));
}

float3 whenle(float3 l, float3 cmp)
{
    return 1.0 - whengt(l, cmp);
}

float3 when_eq(float3 x, float3 y)
{
    return 1.0 - abs(sign(x - y));
}

float3 and(float3 a, float3 b)
{
    return a * b;
}

float3 or(float3 a, float3 b)
{
    return min(a + b, 1.0);
}

float3 xor(float3 a, float3 b)
{
    return (a + b) % 2.0;
}

float3 not(float3 a)
{
    return 1.0 - a;
}

float4 whengt(float4 l, float4 cmp)
{
    return max(sign(l - cmp), 0.0);
}

float4 whenlt(float4 l, float4 cmp)
{
    return max(sign(cmp - l), 0.0);
}

float4 whenge(float4 l, float4 cmp)
{
    return 1.0 - whenlt(l, cmp);
}

float4 when_neq(float4 x, float4 y)
{
    return abs(sign(x - y));
}

float4 whenle(float4 l, float4 cmp)
{
    return 1.0 - whengt(l, cmp);
}

float4 when_eq(float4 x, float4 y)
{
    return 1.0 - abs(sign(x - y));
}

float4 and(float4 a, float4 b)
{
    return a * b;
}

float4 or(float4 a, float4 b)
{
    return min(a + b, 1.0);
}

float4 xor(float4 a, float4 b)
{
    return (a + b) % 2.0;
}

float4 not(float4 a)
{
    return 1.0 - a;
}


static const float4 encode = float4(16777216, 1.0 / 65536, 1.0 / 256, 1.0 / 255.0); 
float4 FloatToRGB(float v)
{
    uint vi = (uint) v;
    float4 c = (float4)0;
    c.r = vi >> 16;
    c.g = vi >> 8 & 0xFF;
    c.b = vi & 0xFF;
    c.rgb *= encode.w;
    c.a = 1;
    return c;
}

float RGBToFloat(float4 c)
{
    c *= 255;
    uint v = (uint) c.r << 16 + (uint) c.g << 8 + (uint) c.b;
    return v;
}

float3 getLookDir(float4x4 viewMatrix)
{
    return viewMatrix._m02_m12_m22;
}
#ifdef VOLUME
float4 getBoxEntryPoint(float3 localCamPos, float3 localCamVec, VolumePS_INPUT input)
{
    const float3 off = float3(0.5, 0.5, 0.5);
    float steps = floor(1 / stepSize * actualSampleDist);
    localCamPos += off;
    float3 invRayDir = 1 / localCamVec;
    float3 firstIntersections = (0 - localCamPos) * invRayDir;
    float3 secondIntersections = (1 - localCamPos) * invRayDir;
    float3 closest = min(firstIntersections, secondIntersections);
    float3 furthest = max(firstIntersections, secondIntersections);
    
    float t0 = max(closest.x, max(closest.y, closest.z));
    float t1 = min(furthest.x, min(furthest.y, furthest.z));
   
    float planeOffset = 1 - frac((t0 - length(localCamPos) - 0.5) * steps);
    t0 += (planeOffset / steps) * enablePlaneAlignment;
    t0 = max(0, t0);
    float thickness = max(0, t1 - t0);
    float3 entry = localCamPos + max(0, t0) * localCamVec;

    // Determine actual depth. If opaque objects is inside volume, ray should end after reaching the opaque object surface.
    float2 texB = input.pos.xy / vViewport.xy;
    float3 front = mul(float4(texVolumeBack.Sample(samplerVolume, texB).xyz, 1), mWorldInv).xyz + off;
    float3 v = entry - front;
    float d = max(0, dot(normalize(v), -localCamVec));
    thickness = d * min(length(v), thickness); 
    return float4(entry, thickness);
}
#endif
#endif
#ifndef DATASTRUCTS_FX
#define DATASTRUCTS_FX
#pragma pack_matrix( row_major )
//--------------------------------------------------------------------------------------
// VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
#define LIGHTS 8
//--------------------------------------------------------------------------------------
// Light Buffer
//--------------------------------------------------------------------------------------
struct LightStruct
{
    int iLightType; //4
    float3 paddingL;
	// the light direction is here the vector which looks towards the light
    float4 vLightDir; //8
    float4 vLightPos; //12
    float4 vLightAtt; //16
    float4 vLightSpot; //(outer angle , inner angle, falloff, free), 20
    float4 vLightColor; //24
    matrix mLightView; //40
    matrix mLightProj; //56
};

struct VSSkinnedInput
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
    int4 bones : BONEIDS;
    float4 boneWeights : BONEWEIGHTS;
};

struct VSSkinnedOutput
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
};

struct VSInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
    float4 c : COLOR;
	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;
};

struct VSInputBatched
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
    float2 t : TEXCOORD;
    float4 c : COLOR; // if batched x: diffuse, y: emissive, z: specular, w: reflect; PBR : albedo
    float4 c1 : COLOR1; // if batched x: ambient, y: specular shininess, z: diffuse alpha; PBR : AO, Roughtness, Metallic
};

struct VSBoneSkinInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;

	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;

	int4 bones : BONEIDS;
	float4 boneWeights : BONEWEIGHTS;

};

//--------------------------------------------------------------------------------------
// VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
struct VSInstancingInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;

	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;

	float4 diffuseC : COLOR1;
	float4 emissiveC : COLOR2;
	float2 tOffset : TEXCOORD5;
};

//--------------------------------------------------------------------------------------
struct PSInput
{
	float4 p : SV_POSITION;
    float4 vEye : POSITION0;
    float3 n : NORMAL; // normal
    float4 wp : POSITION1;
	float4 sp : TEXCOORD1;
	float2 t : TEXCOORD0; // tex coord	
	float3 t1 : TANGENT; // tangent
	float3 t2 : BINORMAL; // bi-tangent	
	float4 c : COLOR; // solid color (for debug)
    float4 c2 : COLOR1; //vMaterialEmissive
    float4 cDiffuse : COLOR2; //vMaterialDiffuse
};

struct PSPlaneGridInput
{
    float4 p : SV_POSITION;
    float2 uv : POSITION0;
    float3 wp : POSITION1;
    float4 sp : POSITION2;
};

struct PSWireframeInput
{
    float4 p : SV_POSITION;
    float z : POSITION0;
};

struct PSInputClip
{
    float4 p : SV_POSITION;
    float4 vEye : POSITION0;
    float3 n : NORMAL; // normal
    float4 wp : POSITION1;
    float4 sp : TEXCOORD1;
    float2 t : TEXCOORD0; // tex coord	
    float3 t1 : TANGENT; // tangent
    float3 t2 : BINORMAL; // bi-tangent	
    float4 c : COLOR; // solid color (for debug)
    float4 c2 : COLOR1; //vMaterialEmissive + vMaterialAmbient * vLightAmbient
    float4 cDiffuse : COLOR2; //vMaterialDiffuse
    float4 clipPlane : SV_ClipDistance0;
    float4 clipPlane5To8 : SV_ClipDistance1;
};

struct PSInputXRay
{
	float4 p : SV_POSITION;
	float4 vEye : POSITION0;
	float3 n : NORMAL; // normal
};

struct PSShadow
{
    float4 p : SV_POSITION;
};


struct PSOITOutput
{
    float4 color : SV_Target0;
    float4 alpha : SV_Target1;
};
//--------------------------------------------------------------------------------------
// CUBE-MAP funcs
//--------------------------------------------------------------------------------------
struct PSInputCube
{
	float4 p : SV_POSITION;
	float3 t : TEXCOORD;
	float4 c : COLOR;
};

//--------------------------------------------------------------------------------------
// Billboard VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
//struct VSInputBT
//{
//	float4 p : POSITION;
//    float4 foreground : COLOR;
//    float4 background : COLOR1;
//	float4 t : TEXCOORD0; // t.xy = texture coords, t.zw = offset in pixels.
//	float4 mr0 : TEXCOORD1;
//	float4 mr1 : TEXCOORD2;
//	float4 mr2 : TEXCOORD3;
//	float4 mr3 : TEXCOORD4;
//};

struct VSInputBT
{
    float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
    float4 mr0 : TEXCOORD6;
    float4 mr1 : TEXCOORD7;
    float4 mr2 : TEXCOORD8;
    float4 mr3 : TEXCOORD9;
};

struct GSInputBT
{
    float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
};

struct VSInputBTInstancing
{
	float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
    float4 mr0 : TEXCOORD6;
    float4 mr1 : TEXCOORD7;
    float4 mr2 : TEXCOORD8;
    float4 mr3 : TEXCOORD9;

	float4 diffuseC : COLOR2;
	float2 tScale : TEXCOORD10;
	float2 tOffset : TEXCOORD11;
};

struct PSInputBT
{
	float4 p : SV_POSITION;
	float4 foreground : COLOR;
    float4 background : COLOR1;
    noperspective
	float2 t : TEXCOORD;
    float4 vEye : POSITION0;
};

//--------------------------------------------------------------------------------------
// Point Or Line VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
struct VSInputPS
{
	float4 p : POSITION;
	float4 c : COLOR;
	float4 mr0 : TEXCOORD0;
	float4 mr1 : TEXCOORD1;
	float4 mr2 : TEXCOORD2;
	float4 mr3 : TEXCOORD3;
};

struct GSInputPS
{
    float4 p : SV_POSITION;
    float4 wp : POSITION0;
	float4 c : COLOR;
    float4 vEye : POSITION1;
};

struct PSInputPS
{
	float4 p : SV_POSITION;
    float4 vEye : POSITION0;
	float4 c : COLOR;   
    float3 tex : TEXCOORD0;
    noperspective
    float3 t : TEXCOORD1;
};

//--------------------------------------------------------------------------------------
// SHADER STRUCTURES
//--------------------------------------------------------------------------------------
struct HSConstantDataOutput
{
	float Edges[3] : SV_TessFactor;
	float Inside : SV_InsideTessFactor;
	float Sign : SIGN;
   
	float3 f3B210 : POSITION3;
	float3 f3B120 : POSITION4;
	float3 f3B021 : POSITION5;
	float3 f3B012 : POSITION6;
	float3 f3B102 : POSITION7;
	float3 f3B201 : POSITION8;
	float3 f3B111 : CENTER;
};

//--------------------------------------------------------------------------------------
struct HSConstantDataOutputQuads
{
	float Edges[4] : SV_TessFactor;
	float Inside[2] : SV_InsideTessFactor;
	float Sign : SIGN;
	float3 vEdgePos[8] : EDGEPOS;
	float3 vInteriorPos[4] : INTERIORPOS;
};

//--------------------------------------------------------------------------------------
struct HSInput
{
	float3 p : POSITION;
	float2 t : TEXCOORD0;
	float3 n : TEXCOORD1;
	float3 t1 : TEXCOORD2;
	float3 t2 : TEXCOORD3;
	float4 c : COLOR;
    float4 c2 : COLOR1;
    float tessF : TESS;
};

//--------------------------------------------------------------------------------------
struct VSIn
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;
};

//
struct PSInputScreenQuad
{
    float4 p : POSITION;
    float4 c : COLOR;
};

//----------------Particle---------------------
struct Particle
{
    float3 position;
    float initEnergy;
    float3 velocity;
    float energy;
    float4 color;
    float3 initAccelleration;
    float dissipRate;
    uint2 TexColRow;
};

//--------------------------------------------------------------------------------
// Inter-stage structures
//--------------------------------------------------------------------------------
struct ParticleVS_INPUT
{
    float4 mr0 : TEXCOORD1;
    float4 mr1 : TEXCOORD2;
    float4 mr2 : TEXCOORD3;
    float4 mr3 : TEXCOORD4;
};
//--------------------------------------------------------------------------------
struct ParticleGS_INPUT
{
    float3 position : Position;
    float energy : Energy;
    float4 color : COLOR0;
    float initEnergy : Energy1;
    uint2 texColRow : TexOff;
};
//--------------------------------------------------------------------------------
struct ParticlePS_INPUT
{
    float4 position : SV_Position;    
	float4 color : COLOR0;
    noperspective
    float2 texcoords : TEXCOORD0;
    float opacity : OPACITY0;
    float z : Position0;
};

struct ScreenDupVS_INPUT
{
    float4 Pos : SV_POSITION;
    noperspective
    float2 Tex : TEXCOORD0;
};

struct MeshOutlinePS_INPUT
{
    float4 Pos : SV_POSITION;
    noperspective
    float2 Tex : TEXCOORD0;
};

struct SpriteVS_INPUT
{
    float2 Pos : POSITION;
    float2 UV : TEXCOORD0;
    float4 Color : COLOR0;
};

struct SpritePS_INPUT
{
    float4 Pos : SV_POSITION;
    float4 Color : COLOR0;
    float2 UV : TEXCOORD0;   
};

struct VolumePS_INPUT
{
    float4 pos : SV_POSITION;
    float4 wp : POSITION0;
};
#endif
#ifndef PSCOMMON_HLSL
#define PSCOMMON_HLSL

#define MESH
#ifndef COMMON_HLSL
#define COMMON_HLSL
#ifndef CBUFFERS_HLSL
#define CBUFFERS_HLSL
#pragma pack_matrix( row_major )
#ifndef DATASTRUCTS_FX
#define DATASTRUCTS_FX
#pragma pack_matrix( row_major )
//--------------------------------------------------------------------------------------
// VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
#define LIGHTS 8
//--------------------------------------------------------------------------------------
// Light Buffer
//--------------------------------------------------------------------------------------
struct LightStruct
{
    int iLightType; //4
    float3 paddingL;
	// the light direction is here the vector which looks towards the light
    float4 vLightDir; //8
    float4 vLightPos; //12
    float4 vLightAtt; //16
    float4 vLightSpot; //(outer angle , inner angle, falloff, free), 20
    float4 vLightColor; //24
    matrix mLightView; //40
    matrix mLightProj; //56
};

struct VSSkinnedInput
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
    int4 bones : BONEIDS;
    float4 boneWeights : BONEWEIGHTS;
};

struct VSSkinnedOutput
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
};

struct VSInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
    float4 c : COLOR;
	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;
};

struct VSInputBatched
{
    float4 p : POSITION;
    float3 n : NORMAL;
    float3 t1 : TANGENT;
    float3 t2 : BINORMAL;
    float2 t : TEXCOORD;
    float4 c : COLOR; // if batched x: diffuse, y: emissive, z: specular, w: reflect; PBR : albedo
    float4 c1 : COLOR1; // if batched x: ambient, y: specular shininess, z: diffuse alpha; PBR : AO, Roughtness, Metallic
};

struct VSBoneSkinInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;

	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;

	int4 bones : BONEIDS;
	float4 boneWeights : BONEWEIGHTS;

};

//--------------------------------------------------------------------------------------
// VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
struct VSInstancingInput
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;

	float4 mr0 : TEXCOORD1;
	float4 mr1 : TEXCOORD2;
	float4 mr2 : TEXCOORD3;
	float4 mr3 : TEXCOORD4;

	float4 diffuseC : COLOR1;
	float4 emissiveC : COLOR2;
	float2 tOffset : TEXCOORD5;
};

//--------------------------------------------------------------------------------------
struct PSInput
{
	float4 p : SV_POSITION;
    float4 vEye : POSITION0;
    float3 n : NORMAL; // normal
    float4 wp : POSITION1;
	float4 sp : TEXCOORD1;
	float2 t : TEXCOORD0; // tex coord	
	float3 t1 : TANGENT; // tangent
	float3 t2 : BINORMAL; // bi-tangent	
	float4 c : COLOR; // solid color (for debug)
    float4 c2 : COLOR1; //vMaterialEmissive
    float4 cDiffuse : COLOR2; //vMaterialDiffuse
};

struct PSPlaneGridInput
{
    float4 p : SV_POSITION;
    float2 uv : POSITION0;
    float3 wp : POSITION1;
    float4 sp : POSITION2;
};

struct PSWireframeInput
{
    float4 p : SV_POSITION;
    float z : POSITION0;
};

struct PSInputClip
{
    float4 p : SV_POSITION;
    float4 vEye : POSITION0;
    float3 n : NORMAL; // normal
    float4 wp : POSITION1;
    float4 sp : TEXCOORD1;
    float2 t : TEXCOORD0; // tex coord	
    float3 t1 : TANGENT; // tangent
    float3 t2 : BINORMAL; // bi-tangent	
    float4 c : COLOR; // solid color (for debug)
    float4 c2 : COLOR1; //vMaterialEmissive + vMaterialAmbient * vLightAmbient
    float4 cDiffuse : COLOR2; //vMaterialDiffuse
    float4 clipPlane : SV_ClipDistance0;
    float4 clipPlane5To8 : SV_ClipDistance1;
};

struct PSInputXRay
{
	float4 p : SV_POSITION;
	float4 vEye : POSITION0;
	float3 n : NORMAL; // normal
};

struct PSShadow
{
    float4 p : SV_POSITION;
};


struct PSOITOutput
{
    float4 color : SV_Target0;
    float4 alpha : SV_Target1;
};
//--------------------------------------------------------------------------------------
// CUBE-MAP funcs
//--------------------------------------------------------------------------------------
struct PSInputCube
{
	float4 p : SV_POSITION;
	float3 t : TEXCOORD;
	float4 c : COLOR;
};

//--------------------------------------------------------------------------------------
// Billboard VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
//struct VSInputBT
//{
//	float4 p : POSITION;
//    float4 foreground : COLOR;
//    float4 background : COLOR1;
//	float4 t : TEXCOORD0; // t.xy = texture coords, t.zw = offset in pixels.
//	float4 mr0 : TEXCOORD1;
//	float4 mr1 : TEXCOORD2;
//	float4 mr2 : TEXCOORD3;
//	float4 mr3 : TEXCOORD4;
//};

struct VSInputBT
{
    float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
    float4 mr0 : TEXCOORD6;
    float4 mr1 : TEXCOORD7;
    float4 mr2 : TEXCOORD8;
    float4 mr3 : TEXCOORD9;
};

struct GSInputBT
{
    float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
};

struct VSInputBTInstancing
{
	float4 p : POSITION;
    float4 foreground : COLOR;
    float4 background : COLOR1;
    float2 t0 : TEXCOORD0;
    float2 t3 : TEXCOORD1;
    float2 offTL : TEXCOORD2;
    float2 offTR : TEXCOORD3;
    float2 offBL : TEXCOORD4;
    float2 offBR : TEXCOORD5;
    float4 mr0 : TEXCOORD6;
    float4 mr1 : TEXCOORD7;
    float4 mr2 : TEXCOORD8;
    float4 mr3 : TEXCOORD9;

	float4 diffuseC : COLOR2;
	float2 tScale : TEXCOORD10;
	float2 tOffset : TEXCOORD11;
};

struct PSInputBT
{
	float4 p : SV_POSITION;
	float4 foreground : COLOR;
    float4 background : COLOR1;
    noperspective
	float2 t : TEXCOORD;
    float4 vEye : POSITION0;
};

//--------------------------------------------------------------------------------------
// Point Or Line VERTEX AND PIXEL SHADER INPUTS
//--------------------------------------------------------------------------------------
struct VSInputPS
{
	float4 p : POSITION;
	float4 c : COLOR;
	float4 mr0 : TEXCOORD0;
	float4 mr1 : TEXCOORD1;
	float4 mr2 : TEXCOORD2;
	float4 mr3 : TEXCOORD3;
};

struct GSInputPS
{
    float4 p : SV_POSITION;
    float4 wp : POSITION0;
	float4 c : COLOR;
    float4 vEye : POSITION1;
};

struct PSInputPS
{
	float4 p : SV_POSITION;
    float4 vEye : POSITION0;
	float4 c : COLOR;   
    float3 tex : TEXCOORD0;
    noperspective
    float3 t : TEXCOORD1;
};

//--------------------------------------------------------------------------------------
// SHADER STRUCTURES
//--------------------------------------------------------------------------------------
struct HSConstantDataOutput
{
	float Edges[3] : SV_TessFactor;
	float Inside : SV_InsideTessFactor;
	float Sign : SIGN;
   
	float3 f3B210 : POSITION3;
	float3 f3B120 : POSITION4;
	float3 f3B021 : POSITION5;
	float3 f3B012 : POSITION6;
	float3 f3B102 : POSITION7;
	float3 f3B201 : POSITION8;
	float3 f3B111 : CENTER;
};

//--------------------------------------------------------------------------------------
struct HSConstantDataOutputQuads
{
	float Edges[4] : SV_TessFactor;
	float Inside[2] : SV_InsideTessFactor;
	float Sign : SIGN;
	float3 vEdgePos[8] : EDGEPOS;
	float3 vInteriorPos[4] : INTERIORPOS;
};

//--------------------------------------------------------------------------------------
struct HSInput
{
	float3 p : POSITION;
	float2 t : TEXCOORD0;
	float3 n : TEXCOORD1;
	float3 t1 : TEXCOORD2;
	float3 t2 : TEXCOORD3;
	float4 c : COLOR;
    float4 c2 : COLOR1;
    float tessF : TESS;
};

//--------------------------------------------------------------------------------------
struct VSIn
{
	float4 p : POSITION;
	float3 n : NORMAL;
	float3 t1 : TANGENT;
	float3 t2 : BINORMAL;
	float2 t : TEXCOORD;
	float4 c : COLOR;
};

//
struct PSInputScreenQuad
{
    float4 p : POSITION;
    float4 c : COLOR;
};

//----------------Particle---------------------
struct Particle
{
    float3 position;
    float initEnergy;
    float3 velocity;
    float energy;
    float4 color;
    float3 initAccelleration;
    float dissipRate;
    uint2 TexColRow;
};

//--------------------------------------------------------------------------------
// Inter-stage structures
//--------------------------------------------------------------------------------
struct ParticleVS_INPUT
{
    float4 mr0 : TEXCOORD1;
    float4 mr1 : TEXCOORD2;
    float4 mr2 : TEXCOORD3;
    float4 mr3 : TEXCOORD4;
};
//--------------------------------------------------------------------------------
struct ParticleGS_INPUT
{
    float3 position : Position;
    float energy : Energy;
    float4 color : COLOR0;
    float initEnergy : Energy1;
    uint2 texColRow : TexOff;
};
//--------------------------------------------------------------------------------
struct ParticlePS_INPUT
{
    float4 position : SV_Position;    
	float4 color : COLOR0;
    noperspective
    float2 texcoords : TEXCOORD0;
    float opacity : OPACITY0;
    float z : Position0;
};

struct ScreenDupVS_INPUT
{
    float4 Pos : SV_POSITION;
    noperspective
    float2 Tex : TEXCOORD0;
};

struct MeshOutlinePS_INPUT
{
    float4 Pos : SV_POSITION;
    noperspective
    float2 Tex : TEXCOORD0;
};

struct SpriteVS_INPUT
{
    float2 Pos : POSITION;
    float2 UV : TEXCOORD0;
    float4 Color : COLOR0;
};

struct SpritePS_INPUT
{
    float4 Pos : SV_POSITION;
    float4 Color : COLOR0;
    float2 UV : TEXCOORD0;   
};

struct VolumePS_INPUT
{
    float4 pos : SV_POSITION;
    float4 wp : POSITION0;
};
#endif


///------------------Constant Buffers-----------------------
//--------------------------------------------------------------------------------------
// Perframe Buffers
//--------------------------------------------------------------------------------------
cbuffer cbTransforms : register(b0)
{
    float4x4 mView;
    float4x4 mProjection;
    float4x4 mViewProjection;
	// camera frustum: 
	// [fov,asepct-ratio,near,far]
    float4 vFrustum;
	// viewport:
	// [w,h,1/w,1/h]
    float4 vViewport;
    // [x, y, w, h]
    float4 vResolution;
	// camera position
    float3 vEyePos;
    bool SSAOEnabled;
    float SSAOBias;
    float SSAOIntensity;
    float TimeStamp; // by seconds
    bool IsPerspective;
    float OITPower;
    float OITSlope;
    int OITWeightMode;
    float DpiScale;
};

#if defined(MESHSIMPLE)
cbuffer cbMeshSimple : register(b1)
{
// Common Parameters
    float4x4 mWorld;
    bool bHasInstances = false;
    float3 padding1;
};
#endif

#if defined(MESH)
//Per model shares between Phong material and PBR material
cbuffer cbMesh : register(b1) 
{
// Common Parameters
    float4x4 mWorld;
    bool bInvertNormal = false;
    bool bHasInstances = false;
    bool bHasInstanceParams = false;
    bool bHasBones = false;
    float4 vParams = float4(0, 0, 0, 0); //Shared with models
    float4 vColor = float4(1, 1, 1, 1); //Shared with models
    float4 wireframeColor;
    bool3 bParams; // Shared with models for enable/disable features
    bool bBatched = false;

// Material Parameters changable
	float minTessDistance = 1;
	float maxTessDistance = 100;
	float minTessFactor = 4;
	float maxTessFactor = 1;

    float4 vMaterialDiffuse = 0.5f; //Kd := surface material's diffuse coefficient
    float4 vMaterialAmbient = 0.25f; //Ka := surface material's ambient coefficient.
    float4 vMaterialEmissive = 0.0f; //Ke := surface material's emissive coefficient
#if !defined(PBR)
    float4 vMaterialSpecular = 0.0f; //Ks := surface material's specular coefficient. If using PBR, vMaterialReflect = float4(ConstantAO, ConstantRoughness, ConstantMetallic, ConstantReflectance);
    float4 vMaterialReflect = 0.0f; //Kr := surface material's reflectivity coefficient. If using PBR, vMaterialSpecular = float4(ClearCoat, ClearCoatRoughness, 0, 0)
#endif
#if defined(PBR)
    float ConstantAO;
    float ConstantRoughness;
    float ConstantMetallic;
    float ConstantReflectance;
    float ClearCoat;
    float ClearCoatRoughness;
    float padding1;
    bool bHasAOMap;
#endif
    bool bHasDiffuseMap = false;
    bool bHasNormalMap = false;
    bool bHasCubeMap = false;
    bool bRenderShadowMap = false;
    bool bHasEmissiveMap = false;
#if !defined(PBR)
    bool bHasAlphaMap = false; // If using PBR, this is used as HasRMAMap.
    bool bHasSpecularMap;    
#endif
#if defined(PBR)
    bool bHasRMMap;    
    bool bHasIrradianceMap; 
#endif
    bool bAutoTengent;
    bool bHasDisplacementMap = false;
    bool bRenderPBR = false;  
    bool bRenderFlat = false; //Enable flat normal rendering
    float sMaterialShininess = 1.0f; //Ps := surface material's shininess

    float4 displacementMapScaleMask = float4(0, 0, 0, 1);
    float4 uvTransformR1;
    float4 uvTransformR2;
    float vertColorBlending;
    float3 padding4;
};
#endif

#if defined(SCREENDUPLICATION)
    cbuffer cbScreenClone : register(b9)
    {
        float4 VertCoord[4];
        float4 TextureCoord[4];
        float4 CursorVertCoord[4];
    };
#endif
#if defined(SCREENQUAD)
    cbuffer cbScreenQuad : register(b9)
    {
        float4x4 mWorld;
        float4 VertCoord[4];
        float4 TextureCoord[4];
    };
#endif
cbuffer cbLights : register(b3)
{
    LightStruct Lights[LIGHTS];
    float4 vLightAmbient = float4(0.2f, 0.2f, 0.2f, 1.0f);
    int NumLights;
    bool bHasEnvironmentMap;
    int NumEnvironmentMapMipLevels;
    float padding;
};

#if defined(POINTLINE) // model for line, point and billboard
//Per model
cbuffer cbPointLineModel : register(b4)
{
    float4x4 mWorld;
    bool bHasInstances = false;
    bool bHasInstanceParams = false;
	float2 padding1;
    float4 pfParams = float4(0, 0, 0, 0); //Shared with line, points and billboard
    float4 pColor = float4(1, 1, 1, 1); //Shared with line, points and billboard
    bool fixedSize;
	bool3 pbParams;
    bool enableDistanceFading;
    float fadeNearDistance;
    float fadeFarDistance;
    bool bHasTexture = false;
    float pTextureScale = 1;
    float pAlphaThreshold = 0;
    bool pEnableBlending = 0;
    float pBlendingFactor = 0;
};
#endif
#if defined(VOLUME) // model for line, point and billboard
//Per model
cbuffer cbVolumeModel : register(b4)
{
    float4x4 mWorld;
    float4x4 mWorldInv;
    float4 pColor;
    float stepSize;
    uint iterationOffset;
    bool enablePlaneAlignment;
    uint maxIterations;
    bool bHasGradientMapX;
    float isoValue;
    float baseSampleDist = .5f;
    float actualSampleDist = .5f;
};
#endif
#if defined(PARTICLE) // model for line, point and billboard
//Per model
cbuffer cbParticleModel : register(b4)
{
    float4x4 mWorld;
    bool bHasInstances = false;
    bool bHasInstanceParams = false;
    bool bHasTexture = false;
	float padding1;
};
#endif
#if defined(PLANEGRID) 
cbuffer cbPlaneGridModel : register(b4)
{
    float4x4 mWorld;
    float gridSpacing; 
    float gridThickness;
    float fadingFactor;
    float planeD;
    float4 pColor;
    float4 gColor;
    bool hasShadowMap;
    int axis;
    int type;
    float padding3;
};
#endif
cbuffer cbShadow : register(b5)
{
    float2 vShadowMapSize;
    bool bHasShadowMap;
    float paddingShadow0;
    float4 vShadowMapInfo;
    float4x4 vLightView;
    float4x4 vLightProjection;
};
#if defined(CLIPPLANE)
cbuffer cbClipping : register(b6)
{
    bool4 EnableCrossPlane;
    bool4 EnableCrossPlane5To8;
    float4 CrossSectionColors;
    int CuttingOperation;
    float3 paddingClipping;
    float4 CrossPlane1Params;
    float4 CrossPlane2Params;
    float4 CrossPlane3Params;
    float4 CrossPlane4Params;
    float4 CrossPlane5Params;
    float4 CrossPlane6Params;
    float4 CrossPlane7Params;
    float4 CrossPlane8Params;
}
#endif

#if defined(BORDEREFFECTS)

cbuffer cbBorderEffect : register(b6)
{
    float4 Color;
    float4x4 Param;
    float viewportScale; // Used to handle if using lower resolution render target for bluring. Scale = Full Res / Low Res;
    float3 padding9;
};
#endif

#if defined(PARTICLE)
cbuffer cbParticleFrame : register(b7)
{
    uint NumParticles;
    float3 ExtraAccelation;

    float TimeFactors;
    float3 DomainBoundsMax;

    float3 DomainBoundsMin;
    uint CumulateAtBound;

    float3 ConsumerLocation;
    float ConsumerGravity;

    float ConsumerRadius;
    float3 RandomVector;

    uint RandomSeed;
    uint NumTexCol;
    uint NumTexRow;
    bool AnimateByEnergyLevel;
    float2 ParticleSize;
    float Turbulance;
    float pad0;
};

cbuffer cbParticleCreateParameters : register(b8)
{
    float3 EmitterLocation;
    float InitialEnergy;

    float EmitterRadius;
    float2 pad2;
    float InitialVelocity;

    float4 ParticleBlendColor;

    float EnergyDissipationRate; //Energy dissipation rate per second
    float3 InitialAcceleration;
};
#endif

#if defined(SSAO)
static const uint SSAOKernalSize = 32;
cbuffer cbSSAO : register(b1)
{
    float4 kernel[SSAOKernalSize];
    float2 noiseScale;
    int texScale; // Used when viewport size does not match texture size
    float radius;    
    float4x4 invProjection;
}
#endif

cbuffer cbMorphTarget : register(b9)
{
	int mtCount; //Number of targets
	int mtPitch; //Pitch between targets for deltas buffer
}

///------------------Textures---------------------
Texture2D texDiffuseMap : register(t0);
Texture2D<float3> texNormalMap : register(t1);

#if !defined(PBR)
Texture2D<uint2> texAlphaMap : register(t2);
Texture2D texSpecularMap : register(t3);
Texture2D<float3> texEmissiveMap : register(t5);
#endif
#if defined(PBR)
Texture2D<float3> texRMMap    : register(t2);
Texture2D<float> texAOMap : register(t3);
Texture2D<float3> texEmissiveMap : register(t5);
TextureCube<float3> texIrradianceMap : register(t21);
#endif
Texture2D<float3> texDisplacementMap : register(t4);
TextureCube<float3> texCubeMap : register(t20); // Radiance Map

Texture2D<float> texShadowMap : register(t30);

Texture2D texSSAOMap : register(t31);

#if defined(SSAO)
Texture2D<float3> texSSAONoise : register(t32);
Texture2D<float> texSSAODepth : register(t33);
#endif

Texture2D texParticle : register(t0);
StructuredBuffer<Particle> SimulationState : register(t0);
Texture2D billboardTexture : register(t0);; // billboard text image

Texture2D texOITColor : register(t10);
Texture2D texOITAlpha : register(t11);

Texture1D texColorStripe1DX : register(t12);
Texture1D texColorStripe1DY : register(t13);

StructuredBuffer<matrix> skinMatrices : register(t40);

StructuredBuffer<float> morphTargetWeights : register(t60);
StructuredBuffer<float3> morphTargetDeltas : register(t61);
StructuredBuffer<int> morphTargetOffsets : register(t62);

Texture2D texSprite : register(t50);

Texture3D texVolume : register(t0);
Texture2D texVolumeFront : register(t1);
Texture2D texVolumeBack : register(t2);
///------------------Samplers-------------------
SamplerState samplerSurface : register(s0);
SamplerState samplerIBL : register(s1);

SamplerState samplerDisplace : register(s3);

SamplerState samplerCube : register(s4);

SamplerComparisonState samplerShadow : register(s5);

SamplerState samplerParticle : register(s6);

SamplerState samplerBillboard : register(s7);

SamplerState samplerSprite : register(s8);

SamplerState samplerVolume : register(s9);

#if defined(SSAO)
SamplerState samplerNoise : register(s1);
#endif
///---------------------UAV-----------------------------

ConsumeStructuredBuffer<Particle> CurrentSimulationState : register(u0);
AppendStructuredBuffer<Particle> NewSimulationState : register(u1);


#endif

#pragma pack_matrix( row_major )


//--------------------------------------------------------------------------------------
// GLOBAL FUNCTIONS
//--------------------------------------------------------------------------------------

//--------------------------------------------------------------------------------------
// From projection frame to window pixel pos.
//--------------------------------------------------------------------------------------
float2 projToWindow(in float4 pos)
{
    return float2(vViewport.x * 0.5 * (1.0 + (pos.x / pos.w)),
                  vViewport.y * 0.5 * (1.0 - (pos.y / pos.w)));
}

//--------------------------------------------------------------------------------------
// From window pixel pos to projection frame at the specified z (view frame). 
//--------------------------------------------------------------------------------------
float4 windowToProj(in float2 pos, in float z, in float w)
{
    return float4(((pos.x * 2.0 * vViewport.z) - 1.0) * w,
                  ((pos.y * 2.0 * vViewport.w) - 1.0) * -w,
                  z, w);
}

//--------------------------------------------------------------------------------------
// From window pixel pos to normalized device coordinates.
//--------------------------------------------------------------------------------------
float2 windowToNdc(in float2 pos)
{
    return float2((pos.x * vViewport.z) * 2.0, (pos.y * vViewport.w) * 2.0);
}

float whengt(float l, float cmp)
{
    return max(sign(l - cmp), 0.0);
}

float whenlt(float l, float cmp)
{
    return max(sign(cmp - l), 0.0);
}

float whenge(float l, float cmp)
{
    return 1.0 - whenlt(l, cmp);
}

float whenle(float l, float cmp)
{
    return 1.0 - whengt(l, cmp);
}

float when_eq(float x, float y)
{
    return 1.0 - abs(sign(x - y));
}

float when_neq(float x, float y)
{
    return abs(sign(x - y));
}

float3 whengt(float3 l, float3 cmp)
{
    return max(sign(l - cmp), 0.0);
}

float3 whenlt(float3 l, float3 cmp)
{
    return max(sign(cmp - l), 0.0);
}

float3 whenge(float3 l, float3 cmp)
{
    return 1.0 - whenlt(l, cmp);
}

float3 when_neq(float3 x, float3 y)
{
    return abs(sign(x - y));
}

float3 whenle(float3 l, float3 cmp)
{
    return 1.0 - whengt(l, cmp);
}

float3 when_eq(float3 x, float3 y)
{
    return 1.0 - abs(sign(x - y));
}

float3 and(float3 a, float3 b)
{
    return a * b;
}

float3 or(float3 a, float3 b)
{
    return min(a + b, 1.0);
}

float3 xor(float3 a, float3 b)
{
    return (a + b) % 2.0;
}

float3 not(float3 a)
{
    return 1.0 - a;
}

float4 whengt(float4 l, float4 cmp)
{
    return max(sign(l - cmp), 0.0);
}

float4 whenlt(float4 l, float4 cmp)
{
    return max(sign(cmp - l), 0.0);
}

float4 whenge(float4 l, float4 cmp)
{
    return 1.0 - whenlt(l, cmp);
}

float4 when_neq(float4 x, float4 y)
{
    return abs(sign(x - y));
}

float4 whenle(float4 l, float4 cmp)
{
    return 1.0 - whengt(l, cmp);
}

float4 when_eq(float4 x, float4 y)
{
    return 1.0 - abs(sign(x - y));
}

float4 and(float4 a, float4 b)
{
    return a * b;
}

float4 or(float4 a, float4 b)
{
    return min(a + b, 1.0);
}

float4 xor(float4 a, float4 b)
{
    return (a + b) % 2.0;
}

float4 not(float4 a)
{
    return 1.0 - a;
}


static const float4 encode = float4(16777216, 1.0 / 65536, 1.0 / 256, 1.0 / 255.0); 
float4 FloatToRGB(float v)
{
    uint vi = (uint) v;
    float4 c = (float4)0;
    c.r = vi >> 16;
    c.g = vi >> 8 & 0xFF;
    c.b = vi & 0xFF;
    c.rgb *= encode.w;
    c.a = 1;
    return c;
}

float RGBToFloat(float4 c)
{
    c *= 255;
    uint v = (uint) c.r << 16 + (uint) c.g << 8 + (uint) c.b;
    return v;
}

float3 getLookDir(float4x4 viewMatrix)
{
    return viewMatrix._m02_m12_m22;
}
#ifdef VOLUME
float4 getBoxEntryPoint(float3 localCamPos, float3 localCamVec, VolumePS_INPUT input)
{
    const float3 off = float3(0.5, 0.5, 0.5);
    float steps = floor(1 / stepSize * actualSampleDist);
    localCamPos += off;
    float3 invRayDir = 1 / localCamVec;
    float3 firstIntersections = (0 - localCamPos) * invRayDir;
    float3 secondIntersections = (1 - localCamPos) * invRayDir;
    float3 closest = min(firstIntersections, secondIntersections);
    float3 furthest = max(firstIntersections, secondIntersections);
    
    float t0 = max(closest.x, max(closest.y, closest.z));
    float t1 = min(furthest.x, min(furthest.y, furthest.z));
   
    float planeOffset = 1 - frac((t0 - length(localCamPos) - 0.5) * steps);
    t0 += (planeOffset / steps) * enablePlaneAlignment;
    t0 = max(0, t0);
    float thickness = max(0, t1 - t0);
    float3 entry = localCamPos + max(0, t0) * localCamVec;

    // Determine actual depth. If opaque objects is inside volume, ray should end after reaching the opaque object surface.
    float2 texB = input.pos.xy / vViewport.xy;
    float3 front = mul(float4(texVolumeBack.Sample(samplerVolume, texB).xyz, 1), mWorldInv).xyz + off;
    float3 v = entry - front;
    float d = max(0, dot(normalize(v), -localCamVec));
    thickness = d * min(length(v), thickness); 
    return float4(entry, thickness);
}
#endif
#endif

float lookUp(in float4 loc, in float2 offset)
{
    return texShadowMap.SampleCmpLevelZero(samplerShadow, loc.xy + offset, loc.z);
}

//--------------------------------------------------------------------------------------
// get shadow color
//--------------------------------------------------------------------------------------
float shadowStrength(float4 sp)
{
    sp = sp / sp.w;
    float2 xy = abs(sp).xy - float2(1, 1);
    
    if (xy.x > 0 || xy.y > 0 || sp.z < 0 || sp.z > 1)
    {
        return 1;
    }
    else
    {
        sp.x = mad(0.5, sp.x, 0.5f);
        sp.y = mad(-0.5, sp.y, 0.5f);

	    //apply shadow map bias
        sp.z -= vShadowMapInfo.z;

	    //// --- not in shadow, hard cut
        //float shadowMapDepth = texShadowMap.Sample(PointSampler, sp.xy+offsets[1]).r;
        //return whengt(shadowMapDepth, sp.z);

	    //// --- basic hardware PCF - single texel
        //float shadowFactor = texShadowMap.SampleCmpLevelZero(samplerShadow, sp.xy, sp.z).r;

	    //// --- PCF sampling for shadow map
        float sum = 0;
        float x = 0, y = 0;
        const float range = 2.5;
        float2 scale = 1 / vShadowMapSize;

	    //// ---perform PCF filtering on a 4 x 4 texel neighborhood
	    [unroll]
        for (y = -range; y <= range; y += 1.0f)
        {
            for (x = -range; x <= range; x += 1.0f)
            {
                sum += lookUp(sp, float2(x, y) * scale);
            }
        }

        float shadowFactor = sum / 36;

        float fixTeil = 1 - vShadowMapInfo.x;
        float nonTeil = vShadowMapInfo.x;
	    // now, put the shadow-strengh into the 0-nonTeil range
        nonTeil = shadowFactor * nonTeil;
        return (fixTeil + nonTeil);
    }
}

#define WeightModes_LinearA 0
#define WeightModes_LinearB 1
#define WeightModes_LinearC 2
#define WeightModes_NonLinear 3

//Ref http://jcgt.org/published/0002/02/09/
PSOITOutput calculateOIT(in float4 color, float z, float zw)
{
    PSOITOutput output = (PSOITOutput) 0;
    float weight = 1;
    z = z - vFrustum.z;
    if (OITWeightMode == WeightModes_LinearA)
        weight = max(0.01f, min(3000.0f, 100 / (0.00001f + pow(abs(z) / 5.0f, abs(OITPower)) + pow(abs(z) / 200.0f, abs(OITPower) * 2))));
    else if (OITWeightMode == WeightModes_LinearB)
        weight = max(0.01f, min(3000.0f, 100 / (0.00001f + pow(abs(z) / 10.0f, abs(OITPower)) + pow(abs(z) / 200.0f, abs(OITPower) * 2))));
    else if (OITWeightMode == WeightModes_LinearC)
        weight = max(0.01f, min(3000.0f, 0.3f / (0.00001f + pow(abs(z) / 200.0f, abs(OITPower)))));
    else if (OITWeightMode == WeightModes_NonLinear)
        weight = max(0.01f, 3e3 * pow(clamp(1.0f - zw * max(OITSlope, 1), 0, 1), abs(OITPower)));

    output.color = float4(color.rgb * color.a, color.a) * (color.a * weight);
        // Blend Func: GL_ZERO, GL_ONE_MINUS_SRC_ALPHA
    output.alpha.a = color.a;
    return output;
}

#if defined(PBR)
static const float PI = 3.14159265f;
static const float EPSILON = 1e-6f;

// Shlick's approximation of Fresnel
// https://en.wikipedia.org/wiki/Schlick%27s_approximation
float3 Fresnel_Shlick(in float3 f0, in float3 f90, in float x)
{
    return f0 + (f90 - f0) * pow(1.f - x, 5);
}

float Filament_F_Schlick(float f0, float VoH) {
    float f = pow(1.0 - VoH, 5.0);
    return f + f0 * (1.0 - f);
}

// https://google.github.io/filament/Filament.md.html#toc4.4
float3 Filament_F_Schlick(float3 f0, float VoH) {
    float f = pow(1.0 - VoH, 5.0);
    return f + f0 * (1.0 - f);
}

// Burley B. "Physically Based Shading at Disney"
// SIGGRAPH 2012 Course: Practical Physically Based Shading in Film and Game Production, 2012.
float Diffuse_Burley(in float NdotL, in float NdotV, in float LdotH, in float roughness)
{
    return Filament_F_Schlick(1, NdotL).x * Filament_F_Schlick(1, NdotV).x;
    //float fd90 = 0.5f + 2.f * roughness * LdotH * LdotH;
    //return Fresnel_Shlick(1, fd90, NdotL).x * Fresnel_Shlick(1, fd90, NdotV).x;
}

// GGX specular D (normal distribution)
// https://www.cs.cornell.edu/~srm/publications/EGSR07-btdf.pdf
float Specular_D_GGX(in float alpha, in float NdotH)
{
    const float alpha2 = alpha * alpha;
    const float lower = (NdotH * NdotH * (alpha2 - 1)) + 1;
    return alpha2 / max(EPSILON, PI * lower * lower);
}

#define MEDIUMP_FLT_MAX    65504.0
#define saturateMediump(x) min(x, MEDIUMP_FLT_MAX)
// https://google.github.io/filament/Filament.md.html#toc4.4
float Filament_D_GGX(in float linearRoughness, in float NoH, in float3 n, in float3 h) {
    float3 NxH = cross(n, h);
    float a = NoH * linearRoughness;
    float k = linearRoughness / (dot(NxH, NxH) + a * a);
    float d = k * k * (1.0 / PI);
    return saturateMediump(d);
}

// Schlick-Smith specular G (visibility) with Hable's LdotH optimization
// http://www.cs.virginia.edu/~jdl/bib/appearance/analytic%20models/schlick94b.pdf
// http://graphicrants.blogspot.se/2013/08/specular-brdf-reference.html
float G_Shlick_Smith_Hable(float alpha, float LdotH)
{
    return rcp(lerp(LdotH * LdotH, 1, alpha * alpha * 0.25f));
}

float V_Kelemen(float LoH) {
    return 0.25 / (LoH * LoH);
}
// A microfacet based BRDF.
//
// alpha:           This is roughness * roughness as in the "Disney" PBR model by Burley et al.
//
// specularColor:   The F0 reflectance value - 0.04 for non-metals, or RGB for metals. This follows model 
//                  used by Unreal Engine 4.
//
// NdotV, NdotL, LdotH, NdotH: vector relationships between,
//      N - surface normal
//      V - eye normal
//      L - light normal
//      H - half vector between L & V.
float3 Specular_BRDF(in float alpha, in float3 specularColor, in float NdotV, in float NdotL, in float LdotH, in float NdotH, in float3 N, in float3 H)
{
    // Specular D (microfacet normal distribution) component
    float specular_D = Filament_D_GGX(alpha, NdotH, N, H);//Specular_D_GGX(alpha, NdotH);

    // Specular Fresnel
    float3 specular_F = Filament_F_Schlick(specularColor, LdotH);//Fresnel_Shlick(specularColor, 1, LdotH);

    // Specular G (visibility) component
    float specular_G = G_Shlick_Smith_Hable(alpha, LdotH);

    return specular_D * specular_G * specular_F;
}

// Diffuse irradiance
float3 Diffuse_IBL(in float3 N)
{
    return texIrradianceMap.Sample(samplerIBL, N).rgb;
}

// Approximate specular image based lighting by sampling radiance map at lower mips 
// according to roughness, then modulating by Fresnel term. 
float3 Specular_IBL(in float3 N, in float3 V, in float lodBias)
{
    float mip = lodBias * NumEnvironmentMapMipLevels;
    float3 dir = reflect(-V, N);
    return texCubeMap.SampleLevel(samplerIBL, dir, mip).rgb;
}
#endif
// Christian Sch�ler, "Normal Mapping without Precomputed Tangents",�ShaderX 5, Chapter 2.6, pp. 131 � 140
// See also follow-up blog post: http://www.thetenthplanet.de/archives/1180
float3x3 CalculateTBN(float3 p, float3 n, float2 tex)
{
    float3 dp1 = ddx(p);
    float3 dp2 = ddy(p);
    float2 duv1 = ddx(tex);
    float2 duv2 = ddy(tex);

    float3x3 M = float3x3(dp1, dp2, cross(dp1, dp2));
    float2x3 inverseM = float2x3(cross(M[1], M[2]), cross(M[2], M[0]));
    float3 t = normalize(mul(float2(duv1.x, duv2.x), inverseM));
    float3 b = normalize(mul(float2(duv1.y, duv2.y), inverseM));
    return float3x3(t, b, n);
}
float3 BiasX2(float3 x)
{
    return 2.0f * x - 1.0f;
}

float3 BiasD2(float3 x)
{
    return 0.5f * x + 0.5f;
}

float3 PeturbNormal(float3 localNormal, float3 position, float3 normal, float2 texCoord)
{
    const float3x3 TBN = CalculateTBN(position, normal, texCoord);
    return normalize(mul(localNormal, TBN));
}
#endif
//--------------------------------------------------------------------------------------
// normal mapping
//--------------------------------------------------------------------------------------
// This function returns the normal in world coordinates.
// The input struct contains tangent (t1), bitangent (t2) and normal (n) of the
// unperturbed surface in world coordinates. The perturbed normal in tangent space
// can be read from texNormalMap.
// The RGB values in this texture need to be normalized from (0, +1) to (-1, +1).
//--------------------------------------------------------------------------------------
// Blinn-Phong Lighting Reflection Model
//--------------------------------------------------------------------------------------
// Returns the sum of the diffuse and specular terms in the Blinn-Phong reflection model.
float4 calcBlinnPhongLighting(float4 LColor, float3 N, float4 diffuse, float3 L, float3 H, float4 specular, float shininess)
{
    //float4 Id = vMaterialTexture * diffuse * saturate(dot(N, L));
    //float4 Is = vMaterialSpecular * pow(saturate(dot(N, H)), sMaterialShininess);
    float4 f = lit(dot(N, L), dot(N, H), shininess);
    float4 Id = f.y * diffuse;
    float4 Is = min(f.z, diffuse.w) * specular;
    return (Id + Is) * LColor;
}


//--------------------------------------------------------------------------------------
// reflectance mapping
//--------------------------------------------------------------------------------------
float3 cubeMapReflection(float4 wp, float3 n, const in float3 I, const in float3 reflectColor)
{
    float3 v = normalize((float3)wp - vEyePos);
    float3 r = reflect(v, n);
    return (1.0f - reflectColor) * I + reflectColor * texCubeMap.Sample(samplerCube, r);
}

float4 lightSurface(float4 wp, in float3 V, in float3 N, float4 diffuse, float4 specular, float shininess, float4 reflectColor)
{
    float4 acc_color = 0;
        // compute lighting
    for (int i = 0; i < NumLights; ++i)
    {
        if (Lights[i].iLightType == 1) // directional
        {
            float3 d = normalize((float3) Lights[i].vLightDir); // light dir	
            float3 h = normalize(V + d);
            acc_color += calcBlinnPhongLighting(Lights[i].vLightColor, N, diffuse, d, h, specular, shininess);
        }
        else if (Lights[i].iLightType == 2)  // point
        {
            float3 d = (float3) (Lights[i].vLightPos - wp); // light dir
            float dl = length(d); // light distance
            if (Lights[i].vLightAtt.w < dl)
            {
                continue;
            }
            d = d / dl; // normalized light dir						
            float3 h = normalize(V + d); // half direction for specular
            float att = 1.0f / (Lights[i].vLightAtt.x + Lights[i].vLightAtt.y * dl + Lights[i].vLightAtt.z * dl * dl);
            acc_color = mad(att, calcBlinnPhongLighting(Lights[i].vLightColor, N, diffuse, d, h, specular, shininess), acc_color);
        }
        else if (Lights[i].iLightType == 3)  // spot
        {
            float3 d = (float3) (Lights[i].vLightPos - wp); // light dir
            float dl = length(d); // light distance
            if (Lights[i].vLightAtt.w < dl)
            {
                continue;
            }
            d = d / dl; // normalized light dir					
            float3 h = normalize(V + d); // half direction for specular
            float3 sd = normalize((float3) Lights[i].vLightDir); // missuse the vLightDir variable for spot-dir

													/* --- this is the OpenGL 1.2 version (not so nice) --- */
													//float spot = (dot(-d, sd));
													//if(spot > cos(vLightSpot[i].x))
													//	spot = pow( spot, vLightSpot[i].y );
													//else
													//	spot = 0.0f;	
													/* --- */

													/* --- this is the  DirectX9 version (better) --- */
            float rho = dot(-d, sd);
            float spot = pow(saturate((rho - Lights[i].vLightSpot.x) / (Lights[i].vLightSpot.y - Lights[i].vLightSpot.x)), Lights[i].vLightSpot.z);
            float att = spot / (Lights[i].vLightAtt.x + Lights[i].vLightAtt.y * dl + Lights[i].vLightAtt.z * dl * dl);
            acc_color = mad(att, calcBlinnPhongLighting(Lights[i].vLightColor, N, diffuse, d, h, specular, shininess), acc_color);
        }
    } 
    // multiply by vertex colors
    //I = I * input.c;
    // get reflection-color
    if (bHasCubeMap)
    {
        acc_color.rgb = cubeMapReflection(wp, N, acc_color.rgb, reflectColor.rgb);
    }
    acc_color.a = diffuse.a;
    return saturate(acc_color);
}
//--------------------------------------------------------------------------------------
// PER PIXEL LIGHTING - BLINN-PHONG
//--------------------------------------------------------------------------------------
// Editor terrain: tiled material atlases and exact packed material coverage.
__TERRAIN_CONSTANTS__
float Coverage(uint2 data, uint id) {
 float a=0;
 [unroll] for(uint i=0;i<6;i++) if(((data.x>>(i*5))&31)==id) a+=((data.y>>(i*5))&31)/31.0;
 return a;
}
float4 AtlasRead(Texture2D image, uint slot, float2 tiled) {
 float2 uv=(float2(slot%atlasColumns,slot/atlasColumns)*tileStride+tileBorder+frac(tiled)*tileSize)/atlasSize;
 return image.SampleGrad(samplerSurface,uv,ddx(tiled)*tileSize/atlasSize,ddy(tiled)*tileSize/atlasSize);
}
float3 AtlasRead(Texture2D<float3> image, uint slot, float2 tiled) {
 float2 uv=(float2(slot%atlasColumns,slot/atlasColumns)*tileStride+tileBorder+frac(tiled)*tileSize)/atlasSize;
 return image.SampleGrad(samplerSurface,uv,ddx(tiled)*tileSize/atlasSize,ddy(tiled)*tileSize/atlasSize);
}
float4 main(PSInput input) : SV_Target {
 float2 pos=clamp(input.t*float2(mapWidth,mapHeight),0,float2(mapWidth-1,mapHeight-1));
 int2 cell=(int2)pos; float2 f=frac(pos);
 int2 next=min(cell+1,int2(mapWidth-1,mapHeight-1));
 uint2 c00=texAlphaMap.Load(int3(cell,0)), c10=texAlphaMap.Load(int3(next.x,cell.y,0));
 uint2 c01=texAlphaMap.Load(int3(cell.x,next.y,0)), c11=texAlphaMap.Load(int3(next,0));
 // The editor can exaggerate and rebase Y. Materials and the shoreline use game units.
 float elevation=(input.wp.y-vMaterialReflect.x)*vMaterialReflect.y;
 float3 geometric=normalize(input.n), albedo=pow(128.0/255.0,2.2), detail=geometric;
 float gloss=0;
 [loop] for(int k=0;k<layerCount;k++) {
  uint id=layerIds[k], slot=atlasSlots[k];
  float coverage=lerp(lerp(Coverage(c00,id),Coverage(c10,id),f.x),lerp(Coverage(c01,id),Coverage(c11,id),f.x),f.y);
  if(coverage<.02) continue;
  float2 top=input.t*worldSize/periods[k]*float2(1,-1);
  // terrain_baking.fx negates world Y before projecting onto the ZY and XY planes.
  float2 sx=float2(input.wp.z/32.0,-elevation)/periods[k],sz=float2(input.wp.x/32.0,-elevation)/periods[k];
  // Coverage alpha also controls the transition between projections (Anno terrain baking).
  float4 topSample=AtlasRead(texDiffuseMap,slot,top);
  float4 xSample=AtlasRead(texDiffuseMap,slot,sx),zSample=AtlasRead(texDiffuseMap,slot,sz);
  float3 axes=abs(geometric);
  float3 blend=pow(max(axes,1e-6),max(.01,16*float3(xSample.a,topSample.a,zSample.a)));
  blend*=step(1e-5,axes); // keep exactly horizontal/vertical surfaces free of cross-projection leakage
  blend/=max(dot(blend,float3(1,1,1)),1e-6);
  float cliff=blend.x+blend.z;
  float4 sample=topSample*blend.y+xSample*blend.x+zSample*blend.z;
  float a=saturate(sharpness[k]*(sample.a-1)+(sharpness[k]+1)*coverage);
  albedo=lerp(albedo,pow(saturate(sample.rgb),2.2),a);
  if(bHasNormalMap) {
   float3 n=AtlasRead(texNormalMap,slot,top).xyz*2-1;n.y=-n.y;
   float3 mapped=0;
   if(blend.y>.001)mapped=PeturbNormal(normalize(n),input.wp.xyz,geometric,input.t)*blend.y;
   if(cliff>.001){
    float3 nx=AtlasRead(texNormalMap,slot,sx).xyz*2-1;
    float3 nz=AtlasRead(texNormalMap,slot,sz).xyz*2-1;
    if(blend.x>.001)mapped+=PeturbNormal(normalize(nx),input.wp.xyz,geometric,sx)*blend.x;
    if(blend.z>.001)mapped+=PeturbNormal(normalize(nz),input.wp.xyz,geometric,sz)*blend.z;
   }
   detail=lerp(detail,normalize(mapped),a);
  }
  if(bHasSpecularMap){
   float3 spec=AtlasRead(texSpecularMap,slot,top).rgb*blend.y;
   if(cliff>.001)spec+=AtlasRead(texSpecularMap,slot,sx).rgb*blend.x+AtlasRead(texSpecularMap,slot,sz).rgb*blend.z;
   float materialGloss=arcticTerrain?lerp(.75*saturate(spec.g),.8,saturate(spec.r)):saturate(spec.r);
   gloss=lerp(gloss,materialGloss,a);
  }
 }
 // Tint is a colour multiplier, converted to linear space before lighting.
 albedo*=pow(max(texEmissiveMap.SampleLevel(samplerSurface,input.t,0).rgb*2,0),2.2);
 if(!arcticTerrain) {
  // Still-water shoreline response from Anno's detailed terrain pass.
  float h=elevation+.05;
  float submerged=saturate(1+h);
  float wetColor=sqrt(submerged*saturate(1-3*h));
  float wetGloss=submerged*saturate(2*(1-2*h));
  albedo*=lerp(1.0,.35,wetColor);
  if(bHasSpecularMap)gloss=lerp(gloss,.65,wetGloss);
 }
 float3 N=normalize(detail),V=normalize(input.vEye.xyz),color=0;
 float shadow=1;
 if(bHasShadowMap && bRenderShadowMap)shadow=shadowStrength(input.sp);
 float roughness=max(.08,1-saturate(gloss));
 for(int i=0;i<NumLights;i++) {
  float3 L;float attenuation=1;
  if(Lights[i].iLightType==1)L=normalize(Lights[i].vLightDir.xyz);
  else {
   float3 delta=Lights[i].vLightPos.xyz-input.wp.xyz;float distance=length(delta);
   if(distance>Lights[i].vLightAtt.w)continue;
   L=delta/max(distance,1e-5);
   attenuation=1/max(dot(Lights[i].vLightAtt.xyz,float3(1,distance,distance*distance)),1e-5);
   if(Lights[i].iLightType==3)attenuation*=pow(saturate((dot(-L,normalize(Lights[i].vLightDir.xyz))-Lights[i].vLightSpot.x)/max(Lights[i].vLightSpot.y-Lights[i].vLightSpot.x,1e-5)),Lights[i].vLightSpot.z);
  }
  float3 litNormal=N;
  if(Lights[i].iLightType==1) {
   float facing=1-dot(geometric,L);
   litNormal=normalize(lerp(N,geometric,saturate(.7*facing*facing)));
  }
  float nl=saturate(dot(litNormal,L)),nv=max(1e-4,dot(litNormal,V));
  float3 H=normalize(V+L);float nh=saturate(dot(litNormal,H)),vh=saturate(dot(V,H));
  // GGX distribution, Schlick visibility and Fresnel; non-metallic terrain.
  float alpha=roughness*roughness;
  float denominator=nh*nh*(alpha*alpha-1)+1;
  float distribution=alpha*alpha/(3.14159265*max(denominator*denominator,1e-7));
  float k=(roughness+1)*(roughness+1)/8;
  float visibility=1/max((nl*(1-k)+k)*(nv*(1-k)+k),1e-5);
  float fresnel=.04+.96*exp2((-5.55473*vh-6.98316)*vh);
  float specular=distribution*visibility*fresnel*.25*saturate(4*gloss);
  color+=(albedo+specular)*nl*Lights[i].vLightColor.rgb*attenuation*(Lights[i].iLightType==1?shadow:1);
 }
 float ao=SSAOEnabled?texSSAOMap.SampleLevel(samplerSurface,input.p.xy*vResolution.zw,0).r:1;
 color+=vLightAmbient.rgb*vMaterialAmbient.rgb*albedo*ao;
 return float4(pow(saturate(color),1.0/2.2),1);
}
#endif
