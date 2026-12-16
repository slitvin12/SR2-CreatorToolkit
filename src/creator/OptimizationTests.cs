using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace CreatorToolkit;

internal sealed partial class FeatureSuite
{
    private sealed class GraphicsBaseline
    {
        internal int Mip,Upload,Renderers,Io,Actors,Other,Width,Height,Fps,Vsync,Particle;
        internal UnityEngine.ThreadPriority Priority;
        internal float TimeScale,FixedDelta;
        internal bool SolveMovement,SolveGrounding,CameraDr,HdDr;
        internal bool DrEnabled,DrForced;
        internal float DrPercentage,DrMin,DrMax;
        internal DynamicResolutionType DrType;
        internal int NativeAmbientCandidates,NativeFoliageCandidates,WorldMipCandidates;
    }
    private GraphicsBaseline _graphicsBefore;
    private GameObject _ambientFixture;
    private readonly List<object> _graphicsProof=new();
    private void CaptureGraphics(string name)=>ScreenCapture.CaptureScreenshot(
        Path.Combine(_app.DataDirectory,"v060-optimization-"+name+".png"));
    private static string ColliderFingerprint()=>string.Join(";",UnityEngine.Object.FindObjectsOfType<Collider>()
        .OrderBy(c=>c.GetInstanceID()).Select(c=>c.GetInstanceID()+":"+c.enabled+":"+c.isTrigger));
    private void WriteGraphicsProof()=>File.WriteAllText(Path.Combine(_app.DataDirectory,"optimization-proof.json"),
        JsonSerializer.Serialize(new{Version=ToolkitMod.Version,CopyOnly=true,Save=_recovery?.TestName,
            Scope="Native API and rendered-size readback on owned copy. Ambient ParticleSystem fixture is explicitly synthetic; native candidates are counted separately. No dedicated VRAM or weak-GPU performance certificate.",
            Rows=_graphicsProof},new JsonSerializerOptions{WriteIndented=true}));
    private void GraphicsRow(string label)
    {
        var opt=_app.Optimization;var camera=Camera.main;
        var handler=camera!=null?DynamicResolutionHandler.GetOrCreateDrsInstanceHandler(camera):null;
        var size=handler?.GetLastScaledSize()??Vector2Int.zero;
        _graphicsProof.Add(new{Label=label,Active=opt.Active,Mip=QualitySettings.globalTextureMipmapLimit,
            ScreenWidth=Screen.width,ScreenHeight=Screen.height,Requested3D=opt.Current.RenderPercent,
            NativeResolvedScale=handler?.GetCurrentScale(),NativeResolvedVector=handler?.GetResolvedScale().ToString("F4"),
            NativeScaledWidth=size.x,NativeScaledHeight=size.y,
            CameraDynamic=camera!=null&&camera.allowDynamicResolution,
            HdCameraDynamic=camera?.GetComponent<HDAdditionalCameraData>()?.allowDynamicResolution,
            UploadMs=QualitySettings.asyncUploadTimeSlice,BackgroundPriority=Application.backgroundLoadingPriority.ToString(),
            ActorsPerFrame=WorldPopulator.ACTORS_PER_FRAME,OtherPerFrame=WorldPopulator.NON_ACTORS_PER_FRAME,
            opt.FoliageManagers,opt.FoliageDraws,opt.LastFoliageBefore,opt.LastFoliageAfter,
            opt.EligibleParticles,opt.ParticleSnapshots,opt.UiTextureRoots,opt.CameraSnapshots,opt.DiscoveryScans,
            opt.RenderSupported,opt.RenderReason,opt.LastRestoreConflicts,opt.StreamingBudgetApplications,
            FixtureMaxParticles=_ambientFixture?.GetComponent<ParticleSystem>()?.main.maxParticles,
            NativeAmbientCandidates=_graphicsBefore?.NativeAmbientCandidates,
            NativeFoliageCandidates=_graphicsBefore?.NativeFoliageCandidates,
            NativeWorldMipCandidates=_graphicsBefore?.WorldMipCandidates});
        WriteGraphicsProof();
    }
    private void BuildOptimizationSteps()
    {
        Add("Optimization / copy guard and exact native baseline",()=>{
            GuardCopy();_app.Optimization.Reset();_graphicsProof.Clear();
            var camera=Camera.main;var asset=GraphicsSettings.currentRenderPipeline?.TryCast<HDRenderPipelineAsset>();
            Require(camera!=null&&asset!=null&&camera.GetComponent<HDAdditionalCameraData>()!=null,
                "The actual native HDRP camera/asset is missing.");
            var dr=asset.currentPlatformRenderPipelineSettings.dynamicResolutionSettings;
            _graphicsBefore=new GraphicsBaseline{
                Mip=QualitySettings.globalTextureMipmapLimit,Upload=QualitySettings.asyncUploadTimeSlice,
                Renderers=QualitySettings.streamingMipmapsRenderersPerFrame,Io=QualitySettings.streamingMipmapsMaxFileIORequests,
                Actors=WorldPopulator.ACTORS_PER_FRAME,Other=WorldPopulator.NON_ACTORS_PER_FRAME,
                Width=Screen.width,Height=Screen.height,Fps=Application.targetFrameRate,Vsync=QualitySettings.vSyncCount,
                Priority=Application.backgroundLoadingPriority,TimeScale=Time.timeScale,FixedDelta=Time.fixedDeltaTime,
                SolveMovement=Controller.Motor._solveMovementCollisions,SolveGrounding=Controller.Motor._solveGrounding,
                CameraDr=camera.allowDynamicResolution,HdDr=camera.GetComponent<HDAdditionalCameraData>().allowDynamicResolution,
                DrEnabled=dr.enabled,DrForced=dr.forceResolution,DrPercentage=dr.forcedPercentage,
                DrMin=dr.minPercentage,DrMax=dr.maxPercentage,DrType=dr.dynResType,Particle=200};
            var ambientNames=new List<string>();var foliageNames=new List<string>();
            foreach(var ps in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
                if(NativeParticleSafety.TryRead(ps,out bool collision,out bool trigger)&&
                    OptimizationPolicy.AmbientParticle(ps.name+" "+ps.transform.parent?.name,collision,trigger))
                {_graphicsBefore.NativeAmbientCandidates++;if(ambientNames.Count<32)ambientNames.Add(ps.name);}
            foreach(var manager in UnityEngine.Object.FindObjectsOfType<DecoInstanceManager>())
            {
                string label=manager.name+" "+manager.decoMesh?.name+" "+manager.decoMaterial?.name;
                if(OptimizationPolicy.Foliage(label,manager.useGPUInstancing,manager.initialized))
                {_graphicsBefore.NativeFoliageCandidates++;if(foliageNames.Count<32)foliageNames.Add(label);}
            }
            foreach(var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
                if(texture!=null&&!texture.WasCollected&&texture.mipmapCount>4&&!texture.ignoreMipmapLimit)
                    _graphicsBefore.WorldMipCandidates++;
            var uiTextures=new Dictionary<int,object>();
            _app.Optimization.VisitLoadedUiTextures(texture=>{
                if(texture==null||texture.WasCollected)return;
                uiTextures.TryAdd(texture.GetInstanceID(),new{texture.name,texture.width,texture.height,
                    Mips=texture.mipmapCount,Readable=texture.isReadable,Ignores=texture.ignoreMipmapLimit,
                    ActiveMip=texture.activeMipmapLimit,Group=texture.mipmapLimitGroup});
            });
            File.WriteAllText(Path.Combine(_app.DataDirectory,"optimization-ui-textures.json"),
                JsonSerializer.Serialize(new{CopyOnly=true,Rows=uiTextures.Values},new JsonSerializerOptions{WriteIndented=true}));
            _app.LoggerInstance.Msg("Native optimization census: ambient="+_graphicsBefore.NativeAmbientCandidates+
                " foliage="+_graphicsBefore.NativeFoliageCandidates+" mipmappedTextures="+_graphicsBefore.WorldMipCandidates+
                " ambientNames="+string.Join("|",ambientNames)+" foliageNames="+string.Join("|",foliageNames));
            Require(_graphicsBefore.Actors>0&&_graphicsBefore.Other>0,"Native population budgets are not positive.");
            _ambientFixture=new GameObject("CreatorToolkitAmbientDustAudit");
            var fixture=_ambientFixture.AddComponent<ParticleSystem>();var main=fixture.main;
            main.maxParticles=_graphicsBefore.Particle;main.playOnAwake=false;fixture.Stop();
            _app.UiForTests.ShowOptimizationForTest();_app.Input.Open();GraphicsRow("baseline");
        },.4f);
        Add("Optimization / native particle collision and trigger safety gates",()=>{
            GuardCopy();var system=_ambientFixture.GetComponent<ParticleSystem>();
            Require(NativeParticleSafety.Supported,"Actual engine particle safety bindings are unavailable; native particles must remain untouched.");
            try
            {
                NativeParticleSafety.SetOwnedFixture(system,true,false);
                Require(NativeParticleSafety.TryRead(system,out bool collision,out bool trigger)&&collision&&!trigger&&
                    !OptimizationPolicy.AmbientParticle(system.name,collision,trigger),"Collision-enabled particles were not rejected.");
                NativeParticleSafety.SetOwnedFixture(system,false,true);
                Require(NativeParticleSafety.TryRead(system,out collision,out trigger)&&!collision&&trigger&&
                    !OptimizationPolicy.AmbientParticle(system.name,collision,trigger),"Trigger-enabled particles were not rejected.");
            }
            finally{NativeParticleSafety.SetOwnedFixture(system,false,false);}
            Require(NativeParticleSafety.TryRead(system,out bool c,out bool t)&&!c&&!t,
                "Owned fixture particle modules did not return to disabled.");
        });
        Add("Optimization / default-off native page capture",()=>{
            GuardCopy();Require(!_app.Optimization.Active&&_app.Optimization.NativeActorRoots==0,
                "Optimization must start off without world-object roots.");
            Require(_app.UiForTests.OptimizationVisibleForTest,"Optimization page did not render.");
            Require(_app.UiForTests.CareHeadersFitForTest,"Long care table header still clips.");
            CaptureGraphics("default");
        },.25f);
        for(int mip=0;mip<=4;mip++)
        {
            int level=mip;
            Add("Optimization / actual mip level "+level,()=>{
                GuardCopy();string colliders=ColliderFingerprint();
                _app.Optimization.Apply(new OptimizationRequest(level,100,100,100,false));
                Require(QualitySettings.globalTextureMipmapLimit==level,"Native global mip setter/readback differs.");
                Require(ColliderFingerprint()==colliders,"Graphics apply changed native colliders or their enabled/trigger state.");
                Require(Screen.width==_graphicsBefore.Width&&Screen.height==_graphicsBefore.Height,
                    "Mipmap setting changed output resolution.");
                GraphicsRow("mip_"+level);
            },.25f);
        }
        Add("Optimization / genuine texture exemptions and no blanket 64x64",()=>{
            GuardCopy();Require(_graphicsBefore.WorldMipCandidates>0,"No genuine native mipmapped textures in the copy.");
            int checkedWorld=0,checkedUi=0;
            foreach(var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
                if(texture!=null&&!texture.WasCollected&&texture.mipmapCount>4&&!texture.ignoreMipmapLimit)
                {Require(texture.activeMipmapLimit>=0,"Native mip readback is invalid.");checkedWorld++;}
            _app.Optimization.VisitLoadedUiTextures(texture=>{
                if(texture!=null&&!texture.WasCollected&&texture.mipmapCount>1)
                {Require(texture.ignoreMipmapLimit,"An actually used native UI texture was not protected: "+texture.name);checkedUi++;}
            });
            Require(checkedWorld>0&&_app.Optimization.UiTextureRoots<=OptimizationPolicy.UiTextureBudget,
                "Native world mip coverage or bounded UI protection failed.");
            _app.LoggerInstance.Msg("Native mip proof: world="+checkedWorld+" mipmapped UI sprite refs="+checkedUi);
        });
        Add("Optimization / one-click profile and native population caps",()=>{
            GuardCopy();string colliders=ColliderFingerprint();_app.Optimization.ApplyPotato();
            var opt=_app.Optimization;
            Require(opt.Active&&opt.Current.Mip==3&&opt.SmoothActive,"Lightweight profile did not apply.");
            Require(WorldPopulator.ACTORS_PER_FRAME==Math.Min(_graphicsBefore.Actors,OptimizationPolicy.ActorBatch)&&
                WorldPopulator.NON_ACTORS_PER_FRAME==Math.Min(_graphicsBefore.Other,OptimizationPolicy.OtherBatch),
                "Actual native model population budgets were not lowered without increasing originals.");
            Require(QualitySettings.asyncUploadTimeSlice<=OptimizationPolicy.UploadMs,
                "Actual async upload time budget was not applied.");
            Require(_ambientFixture.GetComponent<ParticleSystem>().main.maxParticles==
                OptimizationPolicy.ParticleCap(_graphicsBefore.Particle,50),"Explicit native ambient fixture was not capped.");
            Require(ColliderFingerprint()==colliders&&Controller.Motor._solveMovementCollisions==_graphicsBefore.SolveMovement&&
                Controller.Motor._solveGrounding==_graphicsBefore.SolveGrounding&&Time.timeScale==_graphicsBefore.TimeScale&&
                Time.fixedDeltaTime==_graphicsBefore.FixedDelta,"Optimization changed physics or collision behavior.");
        },2.5f);
        Add("Optimization / actual 70 percent HDRP and native-size UI",()=>{
            GuardCopy();var opt=_app.Optimization;var main=Camera.main;
            Require(opt.RenderSupported&&opt.Current.RenderPercent==70,"Native HDRP scale unavailable: "+opt.RenderReason);
            var handler=DynamicResolutionHandler.GetOrCreateDrsInstanceHandler(main);
            float scale=handler.GetCurrentScale();
            var size=handler.GetLastScaledSize();
            Require(Math.Abs(scale-.70f)<.015f&&size.x>0&&size.y>0&&
                size.x<Screen.width&&size.y<Screen.height,
                "Requested 70% is not actual native reduced 3D resolution: "+scale+" / "+size);
            Require(Screen.width==_graphicsBefore.Width&&Screen.height==_graphicsBefore.Height&&
                Application.targetFrameRate==_graphicsBefore.Fps&&QualitySettings.vSyncCount==_graphicsBefore.Vsync,
                "Render scaling changed screen size, cap or VSync.");
            foreach(var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>())
                if(canvas.enabled&&canvas.renderMode==RenderMode.ScreenSpaceCamera&&canvas.worldCamera!=null)
                    Require(canvas.worldCamera!=main&&!canvas.worldCamera.allowDynamicResolution,
                        "A screen-space UI camera is being downscaled.");
            Require(opt.ParticleSnapshots<=OptimizationPolicy.ParticleBudget&&opt.CameraSnapshots<=OptimizationPolicy.CameraBudget&&
                opt.FoliageManagers<=OptimizationPolicy.FoliageBudget&&opt.NativeActorRoots==0,
                "Optimization caches are not bounded value snapshots.");
            if(_graphicsBefore.NativeFoliageCandidates>0)
                Require(opt.FoliageDraws>0&&opt.LastFoliageAfter<=opt.LastFoliageBefore*.401f,
                    "Actual native instanced foliage draw arguments were not reduced.");
            _app.UiForTests.ShowOptimizationForTest();GraphicsRow("potato_70");CaptureGraphics("potato");
        },.25f);
        Add("Optimization / actual render slider minimum",()=>{
            GuardCopy();var current=_app.Optimization.Current;
            _app.Optimization.Apply(current with{RenderPercent=50});
        },2.5f);
        Add("Optimization / actual 50 percent readback and capture",()=>{
            GuardCopy();var handler=DynamicResolutionHandler.GetOrCreateDrsInstanceHandler(Camera.main);
            Require(Math.Abs(handler.GetCurrentScale()-.50f)<.015f,"Native HDRP minimum is not 50%.");
            _app.UiForTests.ShowOptimizationForTest();GraphicsRow("render_50");CaptureGraphics("50");
        },.25f);
        Add("Optimization / exact full restoration, including native fixture",()=>{
            GuardCopy();_app.Optimization.Restore(false);
            Require(!_app.Optimization.Active&&_app.Optimization.UiTextureRoots==0&&
                _app.Optimization.ParticleSnapshots==0&&_app.Optimization.CameraSnapshots==0&&
                _app.Optimization.FoliageManagers==0,"Module retained native roots after restoration.");
            Require(_app.Optimization.LastRestoreConflicts==0,"Restoration encountered unexpected external settings.");
            Require(QualitySettings.globalTextureMipmapLimit==_graphicsBefore.Mip&&
                QualitySettings.asyncUploadTimeSlice==_graphicsBefore.Upload&&
                QualitySettings.streamingMipmapsRenderersPerFrame==_graphicsBefore.Renderers&&
                QualitySettings.streamingMipmapsMaxFileIORequests==_graphicsBefore.Io&&
                Application.backgroundLoadingPriority==_graphicsBefore.Priority&&
                WorldPopulator.ACTORS_PER_FRAME==_graphicsBefore.Actors&&
                WorldPopulator.NON_ACTORS_PER_FRAME==_graphicsBefore.Other,"Native quality/loading values did not exactly restore.");
            var asset=GraphicsSettings.currentRenderPipeline.TryCast<HDRenderPipelineAsset>();
            var dr=asset.currentPlatformRenderPipelineSettings.dynamicResolutionSettings;
            Require(dr.enabled==_graphicsBefore.DrEnabled&&dr.forceResolution==_graphicsBefore.DrForced&&
                dr.forcedPercentage==_graphicsBefore.DrPercentage&&dr.minPercentage==_graphicsBefore.DrMin&&
                dr.maxPercentage==_graphicsBefore.DrMax&&dr.dynResType==_graphicsBefore.DrType,
                "Owned HDRP asset fields did not exactly restore.");
            Require(Camera.main.allowDynamicResolution==_graphicsBefore.CameraDr&&
                Camera.main.GetComponent<HDAdditionalCameraData>().allowDynamicResolution==_graphicsBefore.HdDr,
                "Native camera flags did not restore.");
            Require(_ambientFixture.GetComponent<ParticleSystem>().main.maxParticles==_graphicsBefore.Particle,
                "Explicit native ambient fixture capacity did not restore.");
            _app.UiForTests.ShowOptimizationForTest();GraphicsRow("restored");
        },.4f);
        Add("Optimization / restored page and fixture cleanup",()=>{
            GuardCopy();CaptureGraphics("restored");RetireOptimizationFixtures();_app.CloseMenu();
        },.25f);
        Add("Optimization / repeated reversible profile cycles",()=>{
            GuardCopy();
            for(int i=0;i<3;i++)
            {
                _app.Optimization.ApplyPotato();Require(_app.Optimization.Active,"Repeated profile failed to arm.");
                _app.Optimization.Reset();
                Require(!_app.Optimization.Active&&_app.Optimization.UiTextureRoots==0&&
                    _app.Optimization.LastRestoreConflicts==0&&QualitySettings.globalTextureMipmapLimit==_graphicsBefore.Mip,
                    "Repeated profile failed exact restoration.");
            }
            GraphicsRow("repeated_restore");
        });
        Add("Optimization / deep FPS engine pure policy & 9-language localization",()=>{
            GuardCopy();
            int count=FpsDeepPolicyTests.RunAll((ok,name)=>Require(ok,"DeepFPS policy failed: "+name));
            _app.LoggerInstance.Msg("DeepFPS policy checks passed: "+count);
        });
        Add("Optimization / deep FPS engine live apply and exact vanilla restore",()=>{
            GuardCopy();
            var cam=Camera.main;
            var hdCam=cam.GetComponent<HDAdditionalCameraData>();
            var origSkin=QualitySettings.skinWeights;
            var origAniso=QualitySettings.anisotropicFiltering;
            bool origCrossFade=QualitySettings.enableLODCrossFade;
            bool origProbes=QualitySettings.realtimeReflectionProbes;
            bool origSoft=QualitySettings.softParticles;
            int origMaxLod=QualitySettings.maximumLODLevel;
            bool builtInPipeline=GraphicsSettings.currentRenderPipeline==null;
            bool origSpherical=builtInPipeline&&cam.layerCullSpherical;
            var origCullArr=cam.layerCullDistances;
            float[] origCull=new float[32];
            if(origCullArr!=null)for(int i=0;i<Math.Min(32,origCullArr.Length);i++)origCull[i]=origCullArr[i];
            var origAa=hdCam.antialiasing;

            _app.Optimization.ApplyDeep(FpsEngineRequest.Maximum with{AdaptiveTargetFps=60});
            var deep=_app.Optimization.Deep;
            Require(deep.Active&&deep.LayerCullActive&&(!builtInPipeline||cam.layerCullSpherical),"Deep FPS engine did not arm layer culling.");
            Require(deep.AdaptiveActive&&deep.Request.AdaptiveTargetFps==60,"Adaptive FPS target did not arm.");

            _app.Optimization.Restore(false);
            Require(!deep.Active&&!deep.LayerCullActive&&!deep.AdaptiveActive,"Deep FPS engine retained state after restore.");
            Require(QualitySettings.skinWeights==origSkin&&QualitySettings.anisotropicFiltering==origAniso&&
                QualitySettings.enableLODCrossFade==origCrossFade&&QualitySettings.realtimeReflectionProbes==origProbes&&
                QualitySettings.softParticles==origSoft&&QualitySettings.maximumLODLevel==origMaxLod,
                "QualitySettings scalars did not restore exactly after Deep FPS restore.");
            Require((!builtInPipeline||cam.layerCullSpherical==origSpherical)&&hdCam.antialiasing==origAa,
                "Camera spherical culling or HDRP AA did not restore exactly.");
            var restoredCull=cam.layerCullDistances;
            if(restoredCull!=null)
                for(int i=0;i<Math.Min(32,restoredCull.Length);i++)
                    Require(Math.Abs(restoredCull[i]-origCull[i])<.05f,"Layer cull distance did not restore at layer "+i);
        },.5f);
        Add("Optimization / upscaler, FG clean frames and HDRP FrameSettings live cycle",()=>{
            GuardCopy();
            var cam=Camera.main;var hdCam=cam.GetComponent<HDAdditionalCameraData>();
            int origQueue=QualitySettings.maxQueuedFrames;
            bool origCustom=hdCam.customRenderingSettings;
            bool origCamDrs=cam.allowDynamicResolution,origHdDrs=hdCam.allowDynamicResolution;

            // Apply FG Clean Frames + HDRP FrameSettings pass culling (including Transmission) + safe upscaling at 75%
            var upscaler=_app.Optimization.Upscaler;
            upscaler.EnsureProbed();
            var backend=upscaler.DrsWriteVerified?FpsUpscalerPolicy.BestAvailable(FpsUpscaleBackend.FSR2,upscaler.DlssDetected,upscaler.Fsr2Detected,upscaler.StpSupported):FpsUpscaleBackend.Off;
            _app.Optimization.ApplyUpscaler(new FpsUpscalerRequest(backend,FpsUpscalePreset.Custom,75,50,true,true,FpsFramePassMask.SSGI|FpsFramePassMask.ContactShadows|FpsFramePassMask.SubsurfaceScattering));
            Require(upscaler.Active&&QualitySettings.maxQueuedFrames==origQueue&&hdCam.customRenderingSettings,"FG Clean Frames must never alter maxQueuedFrames and must arm HDRP FrameSettings.");
            if(backend!=FpsUpscaleBackend.Off)
                Require(upscaler.ActiveRenderPercent==75&&cam.allowDynamicResolution&&hdCam.allowDynamicResolution,"HDRP upscaler did not arm at 75% on main camera.");

            _app.Optimization.Restore(false);
            Require(!upscaler.Active&&QualitySettings.maxQueuedFrames==origQueue&&hdCam.customRenderingSettings==origCustom&&
                cam.allowDynamicResolution==origCamDrs&&hdCam.allowDynamicResolution==origHdDrs,"Upscaler / FrameSettings / FG Clean Frames did not restore cleanly.");
        },.5f);
    }
    private void RetireOptimizationFixtures()
    {
        _app.Optimization.Reset();
        if(_ambientFixture!=null&&!_ambientFixture.WasCollected)UnityEngine.Object.Destroy(_ambientFixture);
        _ambientFixture=null;
    }
}

// Pure offline/in-game policy & math test suite for FpsDeepPolicy, FpsAdaptiveController,
// FpsTelemetryPolicy, and FpsLocCatalog (all 9 languages).
internal static class FpsDeepPolicyTests
{
    internal static int RunAll(Action<bool,string> check)
    {
        int passed=0;
        void C(bool ok,string name){check(ok,name);if(ok)passed++;}

        // 1. 9-language localization coverage & zero Cyrillic leakage outside RU
        C(FpsLocCatalog.AllKeys.Count>=40,"loc catalog has full set of deep FPS keys");
        foreach(string key in FpsLocCatalog.AllKeys)
            C(FpsLocCatalog.HasAllLanguages(key),"loc 9-lang clean: "+key);
        C(FpsLocCatalog.For("tab.adaptive","en")=="Auto-FPS"&&FpsLocCatalog.For("tab.adaptive","ru")=="Авто-FPS"&&
            FpsLocCatalog.For("tab.adaptive","ja")=="自動 FPS"&&FpsLocCatalog.For("tab.adaptive","ko")=="자동 FPS"&&
            FpsLocCatalog.For("tab.adaptive","zh")=="自适应 FPS"&&FpsLocCatalog.For("tab.adaptive","unknown")=="Auto-FPS",
            "loc language routing and English fallback");

        // 2. Telemetry math: nearest-rank P99, 1% Low FPS, zero-alloc scratch, bad-sample filtering
        C(!FpsTelemetryPolicy.AcceptDelta(0f,out _)&&!FpsTelemetryPolicy.AcceptDelta(-1f,out _)&&
            !FpsTelemetryPolicy.AcceptDelta(float.NaN,out _)&&!FpsTelemetryPolicy.AcceptDelta(10f,out _)&&
            FpsTelemetryPolicy.AcceptDelta(1f/60f,out float ms60)&&Math.Abs(ms60-16.6667f)<0.01f,
            "telemetry delta validation");
        var ring=new float[100];var scratch=new float[100];
        for(int i=0;i<99;i++)ring[i]=10f; // 100 FPS
        ring[99]=50f; // 1% worst frame = 20 FPS
        var snap=FpsTelemetryPolicy.Summarize(ring,100,scratch);
        C(snap.Valid&&snap.Samples==100&&Math.Abs(snap.P99Ms-50f)<0.01f&&Math.Abs(snap.OnePercentLowFps-20f)<0.1f&&
            snap.AvgFps>90f&&snap.AvgFps<100f&&Math.Abs(snap.MaxMs-50f)<0.01f,
            "telemetry 1% low P99 exact on 100-frame spike");
        C(!FpsTelemetryPolicy.Summarize(null,10,scratch).Valid&&!FpsTelemetryPolicy.Summarize(ring,0,scratch).Valid,
            "telemetry rejects null/empty buffers");
        float ema=FpsTelemetryPolicy.StepEma(0f,60f,0.25f);
        C(ema==60f&&Math.Abs(FpsTelemetryPolicy.StepEma(60f,100f,0.25f)-70f)<0.01f&&
            FpsTelemetryPolicy.StepEma(70f,float.NaN,0.25f)==70f,"telemetry EMA step & NaN safety");

        // 3. Request clamping & presets
        C(!FpsEngineRequest.Off.Any&&FpsEngineRequest.Balanced.Any&&FpsEngineRequest.Maximum.Any,
            "deep engine presets off/balanced/maximum");
        var wild=new FpsEngineRequest(true,true,true,-99,true,999,true,99,true,true,99,true,99,99,77).Clamped();
        C(wild.ActorReliefDistance==24&&wild.LayerCullScalePercent==100&&wild.ShadowCascades==0&&
            wild.SkinWeightsCap==0&&wild.AntialiasingCap==0&&wild.TerrainReliefLevel==2&&wild.AdaptiveTargetFps==0,
            "deep engine request bounds canonicalized");
        foreach(int t in new[]{0,60,90,120,144})C(FpsDeepPolicy.ClampAdaptiveTarget(t)==t,"adaptive target preset "+t);

        // 4. Adaptive tier monotonicity & user-stronger preservation
        var prevEffect=FpsDeepPolicy.ResolveAdaptiveTier(FpsEngineRequest.Off,0);
        for(int tier=1;tier<=4;tier++)
        {
            var cur=FpsDeepPolicy.ResolveAdaptiveTier(FpsEngineRequest.Off,tier);
            C(cur.LodBiasMultiplier<prevEffect.LodBiasMultiplier&&cur.EffectiveRequest.AnyStatic,
                "adaptive tier "+tier+" strictly tightens LOD and activates static relief");
            prevEffect=cur;
        }
        var strongUser=FpsEngineRequest.Maximum with{AdaptiveTargetFps=120};
        var mergedT1=FpsDeepPolicy.ResolveAdaptiveTier(strongUser,1);
        C(mergedT1.EffectiveRequest.DisableVolumetricFog&&mergedT1.EffectiveRequest.ShadowCascades==1&&
            mergedT1.EffectiveRequest.ActorReliefDistance==16,"adaptive tier 1 never weakens stronger user choices");

        // 5. Adaptive controller hysteresis: no oscillation, single-step escalation & recovery
        var ctrl=new FpsAdaptiveController();
        ctrl.SetTarget(60);
        C(ctrl.TargetFps==60&&ctrl.Tier==0,"adaptive controller starts at tier 0");
        // Short 1.5s hitch should NOT escalate
        bool changed=false;
        for(int i=0;i<3;i++)changed|=ctrl.Step(40f,30f,0.5f,true);
        C(!changed&&ctrl.Tier==0&&ctrl.Phase==FpsAdaptivePhase.Rising,"transient 1.5s dip does not escalate");
        // Sustained drop for >=2.5s escalates exactly 1 tier (never jumps straight to 4)
        for(int i=0;i<3;i++)changed|=ctrl.Step(40f,30f,0.5f,true);
        C(changed&&ctrl.Tier==1,"sustained drop escalates by exactly one tier");
        // Immediately during cooldown it cannot escalate again
        C(!ctrl.Step(35f,25f,0.5f,true)&&ctrl.Tier==1,"escalation respects cooldown");
        // Deadband (56..63 FPS for target 60) holds steady without thrashing
        for(int i=0;i<20;i++)ctrl.Step(58f,52f,0.5f,true);
        C(ctrl.Tier==1&&ctrl.Phase==FpsAdaptivePhase.Steady,"deadband holds tier steady without oscillation");
        // Uneligible (menu/loading/benchmark) pauses and does not change tier
        C(!ctrl.Step(20f,10f,1.0f,false)&&ctrl.Tier==1&&ctrl.Phase==FpsAdaptivePhase.Paused,"uneligible state pauses adaptive scaling");
        // Sustained headroom > 107% (65+ FPS) and 1% low > 80% (50+ FPS) for >=6s after cooldown steps down to 0
        for(int i=0;i<25;i++)ctrl.Step(72f,62f,0.5f,true);
        C(ctrl.Tier==0,"sustained headroom steps tier smoothly back down to 0");
        // Resetting target to 0 returns cleanly to tier 0
        for(int i=0;i<8;i++)ctrl.Step(30f,20f,0.5f,true);
        C(ctrl.Tier>=1,"re-escalated under heavy load");
        ctrl.SetTarget(0);
        C(ctrl.Tier==0&&ctrl.TargetFps==0,"disabling adaptive target resets tier immediately");

        // 6. Actor relief hysteresis & safety filters
        C(FpsDeepPolicy.AnimatorTier(10*10,24,0)==0&&FpsDeepPolicy.AnimatorTier(25*25,24,0)==1&&
            FpsDeepPolicy.AnimatorTier(50*50,24,0)==2,"animator tier escalates at 1x and 2x radius");
        C(FpsDeepPolicy.AnimatorTier(21*21,24,1)==1&&FpsDeepPolicy.AnimatorTier(18*18,24,1)==0,
            "animator tier keeps 5m hysteresis band");
        C(!FpsDeepPolicy.CullLooseShadow(20*20,24,false)&&FpsDeepPolicy.CullLooseShadow(25*25,24,false)&&
            FpsDeepPolicy.CullLooseShadow(22*22,24,true)&&!FpsDeepPolicy.CullLooseShadow(19*19,24,true),
            "loose shadow culling keeps 4m hysteresis band");
        C(FpsDeepPolicy.MaySleepLooseItem(false,false,30*30,24,0f,0f)&&
            !FpsDeepPolicy.MaySleepLooseItem(true,false,30*30,24,0f,0f)&&
            !FpsDeepPolicy.MaySleepLooseItem(false,true,30*30,24,0f,0f)&&
            !FpsDeepPolicy.MaySleepLooseItem(false,false,30*30,24,0.5f,0f)&&
            !FpsDeepPolicy.MaySleepLooseItem(false,false,10*10,24,0f,0f),
            "loose item sleep excludes held, kinematic, moving, and nearby items");
        C(FpsDeepPolicy.ShouldWakeLooseItem(true,100*100,24)&&FpsDeepPolicy.ShouldWakeLooseItem(false,10*10,24)&&
            !FpsDeepPolicy.ShouldWakeLooseItem(false,30*30,24),"loose item wake respects approach & hold");
        C(FpsDeepPolicy.SafeActorParticle("PlortSparkle",false,false)&&
            !FpsDeepPolicy.SafeActorParticle("PlortSparkle",true,false)&&
            !FpsDeepPolicy.SafeActorParticle("PlortSparkle",false,true)&&
            !FpsDeepPolicy.SafeActorParticle("RadAuraFx",false,false)&&
            !FpsDeepPolicy.SafeActorParticle("TarrBiteFx",false,false)&&
            !FpsDeepPolicy.SafeActorParticle("BoomExplosion",false,false),
            "actor particle filter protects collision, trigger, and hazard VFX");

        // 7. Spherical layer culling safety
        var origLayers=new float[32];origLayers[11]=50f; // pre-existing tighter layer
        var built=FpsDeepPolicy.BuildLayerCullDistances(origLayers,1000f,75,1,15,18,11,17,22);
        C(built[0]==0f,"layer 0 (Default/terrain/landmarks) is never culled");
        C(built[11]==50f,"existing tighter layer cull distance is never extended");
        C(built[15]>0f&&built[15]<1000f&&built[1]>0f&&built[1]<built[15],"FX and actor layers culled spherically before far clip");
        C(built[4]==0f&&built[5]==0f,"Water and UI layers stay untouched");

        // 8. Terrain relief bounds
        C(FpsDeepPolicy.TerrainPixelError(5f,1)>5f&&FpsDeepPolicy.TerrainPixelError(5f,2)>FpsDeepPolicy.TerrainPixelError(5f,1)&&
            FpsDeepPolicy.TerrainDetailDensity(1f,1)<1f&&FpsDeepPolicy.TerrainDetailDensity(1f,2)<FpsDeepPolicy.TerrainDetailDensity(1f,1)&&
            FpsDeepPolicy.TerrainBillboardDistance(100f,1)<100f&&FpsDeepPolicy.TerrainBillboardDistance(100f,2)<FpsDeepPolicy.TerrainBillboardDistance(100f,1),
            "terrain relief scales pixel error, detail density, and tree billboards monotonically");

        // 9. Upscaler, Low-Latency FG Pacing & HDRP FrameSettings pass policies
        C(!FpsUpscalerRequest.Off.Any&&FpsUpscalerRequest.BalancedPasses.Any&&FpsUpscalerRequest.MaximumPasses.Any,
            "upscaler presets off/balanced/maximum");
        var badUp=new FpsUpscalerRequest((FpsUpscaleBackend)99,(FpsUpscalePreset)99,-50,999,true,true,(FpsFramePassMask)int.MaxValue).Clamped();
        C(badUp.Backend==FpsUpscaleBackend.Off&&badUp.Preset==FpsUpscalePreset.Quality&&
            badUp.CustomScalePercent==75&&badUp.SharpnessPercent==100&&badUp.DisabledPasses==FpsFramePassMask.All,
            "upscaler request clamps invalid enums, scale, sharpness, and pass bits");
        C(FpsUpscalerPolicy.ResolveRenderPercent(FpsUpscaleBackend.Off,FpsUpscalePreset.Performance,50)==100&&
            FpsUpscalerPolicy.ResolveRenderPercent(FpsUpscaleBackend.DLSS,FpsUpscalePreset.NativeAA,67)==100&&
            FpsUpscalerPolicy.ResolveRenderPercent(FpsUpscaleBackend.DLSS,FpsUpscalePreset.Quality,80)==67&&
            FpsUpscalerPolicy.ResolveRenderPercent(FpsUpscaleBackend.FSR2,FpsUpscalePreset.Balanced,80)==58&&
            FpsUpscalerPolicy.ResolveRenderPercent(FpsUpscaleBackend.STP,FpsUpscalePreset.Performance,80)==50&&
            FpsUpscalerPolicy.ResolveRenderPercent(FpsUpscaleBackend.TAAU,FpsUpscalePreset.Custom,83)==83&&
            FpsUpscalerPolicy.ResolveRenderPercent(FpsUpscaleBackend.TAAU,FpsUpscalePreset.Custom,20)==50,
            "upscaler render percent presets and custom bounds");
        C(FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(90,0,true)==90&&
            FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(90,1,true)==85&&
            FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(90,2,true)==75&&
            FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(90,3,true)==65&&
            FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(90,4,true)==55&&
            FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(67,1,true)==67&&
            FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(67,4,true)==55&&
            FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(90,4,false)==90,
            "adaptive DRS strictly monotone and never raises above user baseline");
        C(FpsUpscalerPolicy.DlssQualityValue(FpsUpscalePreset.Performance)==0u&&
            FpsUpscalerPolicy.DlssQualityValue(FpsUpscalePreset.Balanced)==1u&&
            FpsUpscalerPolicy.DlssQualityValue(FpsUpscalePreset.Quality)==2u&&
            FpsUpscalerPolicy.DlssQualityValue(FpsUpscalePreset.NativeAA)==2u&&
            FpsUpscalerPolicy.DlssQualityValue(FpsUpscalePreset.UltraPerformance)==3u,
            "verified DLSSQuality enum integer mapping");
        C(FpsUpscalerPolicy.Fsr2QualityValue(FpsUpscalePreset.Quality)==0u&&
            FpsUpscalerPolicy.Fsr2QualityValue(FpsUpscalePreset.NativeAA)==0u&&
            FpsUpscalerPolicy.Fsr2QualityValue(FpsUpscalePreset.Balanced)==1u&&
            FpsUpscalerPolicy.Fsr2QualityValue(FpsUpscalePreset.Performance)==2u&&
            FpsUpscalerPolicy.Fsr2QualityValue(FpsUpscalePreset.UltraPerformance)==3u,
            "verified FSR2Quality enum integer mapping");
        C(FpsUpscalerPolicy.BestAvailable(FpsUpscaleBackend.DLSS,false,true,true)==FpsUpscaleBackend.FSR2&&
            FpsUpscalerPolicy.BestAvailable(FpsUpscaleBackend.DLSS,false,false,true)==FpsUpscaleBackend.STP&&
            FpsUpscalerPolicy.BestAvailable(FpsUpscaleBackend.FSR2,false,false,false)==FpsUpscaleBackend.TAAU&&
            FpsUpscalerPolicy.BestAvailable(FpsUpscaleBackend.DLSS,true,true,true)==FpsUpscaleBackend.DLSS,
            "upscaler fallback ladder DLSS -> FSR2 -> STP -> TAAU");
        C(FpsUpscalerPolicy.UseFullResUpscaler(FpsUpscaleBackend.DLSS,100)&&
            FpsUpscalerPolicy.UseFullResUpscaler(FpsUpscaleBackend.FSR2,100)&&
            !FpsUpscalerPolicy.UseFullResUpscaler(FpsUpscaleBackend.DLSS,67)&&
            !FpsUpscalerPolicy.UseFullResUpscaler(FpsUpscaleBackend.STP,100),
            "full-res upscaler flag triggers only for DLAA / FSR2 Native AA at 100%");
        C(FpsUpscalerPolicy.CountDisabledPasses(FpsFramePassMask.None)==0&&
            FpsUpscalerPolicy.CountDisabledPasses(FpsFramePassMask.All)==12&&
            FpsUpscalerPolicy.CountDisabledPasses(FpsUpscalerRequest.BalancedPasses.DisabledPasses)==3&&
            FpsUpscalerPolicy.CountDisabledPasses(FpsUpscalerRequest.MaximumPasses.DisabledPasses)==11,
            "HDRP FrameSettings pass bit count");

        return passed;
    }
}