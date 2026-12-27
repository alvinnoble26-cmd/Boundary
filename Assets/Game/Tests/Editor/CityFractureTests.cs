using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class CityFractureTests
{
    [UnityEngine.TestTools.UnityTearDown]
    public System.Collections.IEnumerator RestoreEditMode()
    {
        if (Application.isPlaying) yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [Test]
    public void HeavyHitsOpenHullInOneOrTwoHitsAndBullseyeStaysSurgical()
    {
        Assert.That(CityFractureRules.Damage(32,1),Is.GreaterThanOrEqualTo(1));
        float edge=CityFractureRules.Damage(25,0.1f);
        Assert.That(edge,Is.LessThan(1));
        Assert.That(edge*2,Is.LessThan(1));
        Assert.That(CityFractureRules.Damage(6,1),Is.Zero);
        Assert.That(CityFractureRules.Budget(CityImpactKind.Bullseye),Is.EqualTo(2));
        Assert.That(CityFractureRules.Weight(CityImpactKind.Bullseye,Vector3.right*3,Vector3.forward,0),Is.Zero);
    }

    [Test]
    public void EachToolSelectsItsOwnCutVolume()
    {
        Assert.That(CityFractureRules.Weight(CityImpactKind.Slice,new Vector3(3,0,10),Vector3.forward,20),Is.Positive);
        Assert.That(CityFractureRules.Weight(CityImpactKind.Slice,new Vector3(0,2,10),Vector3.forward,20),Is.Zero);
        Assert.That(CityFractureRules.Weight(CityImpactKind.Charge,new Vector3(2.4f,0,5),Vector3.forward,9),Is.Zero);
        Assert.That(CityFractureRules.Weight(CityImpactKind.Hollow,new Vector3(2.4f,0,80),Vector3.forward,100),Is.GreaterThan(0.45f));
        Assert.That(CityFractureRules.Weight(CityImpactKind.Hollow,new Vector3(6,0,80),Vector3.forward,100),Is.InRange(0.01f,0.18f));
        Assert.AreEqual(ColiseumMap.Selected,CityFractureRules.Weight(CityImpactKind.Repel,Vector3.back*5,Vector3.forward,0)>0);
        Assert.That(CityFractureRules.Weight(CityImpactKind.Attract,Vector3.back*5,Vector3.forward,0),Is.Positive);
        Assert.That(CityFractureRules.Weight(CityImpactKind.Spider,Vector3.up*3,Vector3.down,0),Is.Zero);
        Assert.That(CityFractureRules.Weight(CityImpactKind.Spider,Vector3.down*3,Vector3.down,0),Is.Positive);
    }

    [Test]
    public void BarrageDampsAndOrbitUsesTheReplicatedClock()
    {
        CityChunkState seed=new CityChunkState{origin=new Vector3(1,3,7),velocity=new Vector3(30,8,0),
            rotation=Quaternion.Euler(65,90,30),seed=147,startedAt=1000};
        float SpeedAt(float age)=>(CityFractureRules.TravelIntegral(age+0.001f)-CityFractureRules.TravelIntegral(age))*1000f;
        Assert.That(SpeedAt(0.2f),Is.EqualTo(1).Within(0.001f));
        Assert.That(SpeedAt(0.55f),Is.InRange(0.07f,0.11f));
        Assert.That(SpeedAt(0.749f),Is.LessThan(0.015f));
        CityFractureRules.Pose(seed,1000.75,Vector3.zero,out var frozen,out _);
        CityFractureRules.Pose(seed,1337,Vector3.zero,out var drifted,out var restRotation);
        Assert.Less(Vector3.Distance(frozen,drifted),0.22f);
        Assert.Less(Vector3.Angle(restRotation*Vector3.up,Vector3.up),5);
        CityFractureRules.Pose(seed,1337,Vector3.one*100,out var lateJoin,out _);
        Assert.AreEqual(drifted,lateJoin,"Free debris samples the same clock across frame rates and observers.");
        seed.motion=CityChunkMotion.Shield;
        CityFractureRules.Pose(seed,1001,Vector3.right*30,out var orbiter,out _);
        Assert.That(Vector3.Distance(orbiter,Vector3.right*30),Is.InRange(2.8f,3.2f));
    }

#if !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
    [TestCase(-2f, 12.000000f)]
    [TestCase(0f, 12.000000f)]
    [TestCase(1f, 12.886353f)]
    [TestCase(2.5f, 15.948395f)]
    [TestCase(4f, 24.066382f)]
    [TestCase(5f, 36.000000f)]
    [TestCase(12f, 36.000000f)]
    public void GravityWellHoldFollowsExponentialCurveAndCaps(float seconds, float previousDamage)
    {
        var damage = typeof(PlayerAbilities).GetMethod("GravityWellDamage", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That((float)damage.Invoke(null, new object[] { seconds }), Is.EqualTo(previousDamage*1.5f).Within(.001f));
    }
#endif

    [Test]
    public void FractureCutsVaryAndPartitionThePanelWithoutOverlap()
    {
        var a=new Bounds[7];
        var b=new Bounds[7];
        var counts=new System.Collections.Generic.HashSet<int>();
        var size=new Vector3(9,4,.3f);
        for (int seed=1;seed<=96;seed++)
        {
            int count=CityFractureRules.SplitPanel(a,size,Vector3.right,82,seed);
            counts.Add(count);
            Assert.AreEqual(count,CityFractureRules.SplitPanel(b,size,Vector3.right,82,seed));
            float volume=0;
            for (int j=0;j<count;j++)
            {
                Assert.AreEqual(a[j],b[j]);
                var dimensions=a[j].size;
                volume+=dimensions.x*dimensions.y*dimensions.z;
                for (int k=0;k<j;k++)
                {
                    var overlap=Vector3.Min(a[j].max,a[k].max)-Vector3.Max(a[j].min,a[k].min);
                    Assert.LessOrEqual(Mathf.Min(overlap.x,overlap.y,overlap.z),.0001f);
                }
            }
            Assert.AreEqual(size.x*size.y*size.z,volume,.0001f);
        }
        Assert.GreaterOrEqual(counts.Count,4);
    }

    [Test]
    public void DebrisRespondsToMassForceAndAbilityDirection()
    {
        Vector3 Kick(CityImpactKind kind,float size,float force,int seed) =>
            CityFractureRules.DebrisImpulse(kind,Vector3.forward,Vector3.right*8,
                Vector3.up,Vector3.one*size,force,.75f,seed);
        for (int i=1;i<=64;i++)
        {
            Assert.Less(Kick(CityImpactKind.Attract,1,50,i).x,0);
            Assert.Greater(Kick(CityImpactKind.Repel,1,50,i).x,0);
            Assert.Less(Kick(CityImpactKind.Jet,1,50,i).y,0);
            var shot=Kick(CityImpactKind.Charge,1,50,i);
            Assert.Greater(shot.z,0);
            Assert.Greater(shot.magnitude,Kick(CityImpactKind.Charge,3,50,i).magnitude);
            Assert.Greater(shot.magnitude,Kick(CityImpactKind.Charge,1,25,i).magnitude);
            Assert.Greater(Vector3.Angle(shot,Kick(CityImpactKind.Charge,1,50,i+1)),.01f);
        }
    }

    [TestCase(false, 80, 4, 12)]
    [TestCase(true, 112, 3, 3)]
    public void FragmentsUseSolidChipsOrThinSlivers(bool glass, int count, int vertices, int indices)
    {
        var build = typeof(CityFractureWorld).Assembly.GetType("CityFractureEffects")
            .GetMethod("BuildFragments", BindingFlags.Static | BindingFlags.NonPublic);
        var mesh = (Mesh)build.Invoke(null, new object[] { glass });
        try
        {
            Assert.AreEqual(count * vertices, mesh.vertexCount);
            Assert.AreEqual(count * indices, mesh.triangles.Length);
            Assert.AreEqual(mesh.vertexCount, mesh.normals.Length);
        }
        finally { Object.DestroyImmediate(mesh); }
    }

    [Test]
    public void FractureAudioAndBurstShaderArePackaged()
    {
        foreach (string clip in new[] {"StoneChip", "StoneCrush", "StoneThud", "GlassTick", "GlassBreak", "WellImplosion"})
        {
            var sound=Resources.Load<AudioClip>("Boundary/"+clip);
            Assert.IsNotNull(sound,clip);
            Assert.Greater(sound.samples,0);
            if (clip != "GlassBreak" && clip != "WellImplosion") Assert.Less(sound.length,.25f);
            Assert.AreEqual(1,sound.channels);
        }
        var shader=Resources.Load<Shader>("Boundary/CityShardBurst");
        Assert.IsNotNull(shader);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
    }

    [Test]
    public void FractureTuningAndShardMaterialArePackaged()
    {
        var tuning=Resources.Load<CityFractureTuning>("Boundary/CityFractureTuning");
        Assert.IsNotNull(tuning);
        Assert.That(tuning.activePlatforms,Is.InRange(8,CityFractureRules.ChunkCap));
        Assert.That(tuning.shortestBlackout,Is.InRange(5,8));
        Assert.That(tuning.longestBlackout,Is.InRange(tuning.shortestBlackout,8));
        var shader=Resources.Load<Shader>("Boundary/StasisShard");
        Assert.IsNotNull(shader);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    [Test]
    public void OnlyDirectFacadeHitsPeelAPlatformTowardTheShooter()
    {
        Vector3 center=new Vector3(7,4,-8);
        Quaternion facing=Quaternion.Euler(0,63,0);
        Vector3 size=new Vector3(3.3f,4.9f,0.22f);
        Vector3 outward=facing*Vector3.back;
        Vector3 front=center+outward*size.z*0.5f;
        var shard=new CityChunkState {size=new Vector3(4.1f,0.32f,3.3f),seed=122,
            rotation=facing,velocity=-outward*14};
        Assert.IsFalse(CityFractureRules.TryPeelFoothold(ref shard,center,size,facing,front+Vector3.left*4,-outward),
            "A nearby impact must not build a second step from splash damage.");
        Assert.IsFalse(CityFractureRules.TryPeelFoothold(ref shard,center,size,facing,
            center+Vector3.up*size.y*0.5f,Vector3.down));
        Assert.IsFalse(CityFractureRules.TryPeelFoothold(ref shard,center,size,facing,front,outward));
        Assert.IsTrue(CityFractureRules.TryPeelFoothold(ref shard,center,size,facing,front,-outward));
        CityFractureRules.Pose(shard,1,Vector3.zero,out var settled,out var angle);
        for(int i=0;i<8;i++)
        {
            Vector3 corner=Vector3.Scale(shard.size,new Vector3((i&1)==0 ? -.5f : .5f,
                (i&2)==0 ? -.5f : .5f,(i&4)==0 ? -.5f : .5f));
            Assert.Greater(Vector3.Dot(settled+angle*corner-front,outward),0.1f);
        }
        Assert.Less(settled.y+shard.size.y*0.5f,front.y-0.4f);
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator FighterPassesThroughRubbleAtThePoolLimit()
    {
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
            UnityEditor.SceneManagement.NewSceneMode.Single);
        yield return new UnityEngine.TestTools.EnterPlayMode();
        var scene=UnityEngine.SceneManagement.SceneManager.CreateScene("Isolated breach traversal",
            new UnityEngine.SceneManagement.CreateSceneParameters(UnityEngine.SceneManagement.LocalPhysicsMode.Physics3D));
        var physics=scene.GetPhysicsScene();
        var root=new GameObject("Breach traversal");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,scene);
        try
        {
            var world=root.AddComponent<CityFractureWorld>();
            var glass=new GameObject("Pressure glass");
            glass.transform.SetParent(root.transform,false);
            glass.layer=3;
            var pane=glass.AddComponent<BoxCollider>();
            pane.size=new Vector3(3.3f,4.9f,0.22f);
            world.RegisterPanel(0,pane,null);
            world.CompleteRegistration(true);
            Physics.SyncTransforms();
            Assert.IsTrue(physics.Raycast(Vector3.back*7,Vector3.forward,out var hit,10,1<<3));
            Assert.AreSame(pane,hit.collider);
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            // Supply a local replication dictionary, then use the same post-validation
            // strike and observer callbacks as a server authority. No transport is needed.
            var controller=root.AddComponent<BoundaryMatchController>();
            typeof(CityFractureWorld).GetMethod("Bind",flags).Invoke(world,new object[]{controller});
            var strike=typeof(CityFractureWorld).GetMethod("ApplyStrike",flags);
            // Exercise accumulated strain below the new one-shot structural threshold.
            var impact=new object[]{CityImpactKind.Bullseye,hit.point,Vector3.forward,19f,null,-1f};
            Assert.AreEqual(0,strike.Invoke(world,impact));
            Assert.IsTrue(pane.enabled);
            Assert.AreEqual(1,strike.Invoke(world,impact));
            Assert.IsFalse(pane.enabled);
            var snapshots=(System.Collections.Generic.IDictionary<int,CityChunkState>)typeof(BoundaryMatchController)
                .GetField("CityChunks",flags).GetValue(controller);
            Assert.AreEqual(1,snapshots.Count);
            var shard=snapshots[0];
            var replayChunk=typeof(CityFractureWorld).GetMethod("ApplyChunk",flags);
            var allocate=typeof(CityFractureWorld).GetMethod("NextSlot",flags);
            replayChunk.Invoke(world,new object[]{0,shard,false,shard.startedAt+1});
            var landing=root.transform.Find("Stasis debris pool").GetChild(0);
            var collider=landing.GetComponent<Collider>();
            Assert.IsFalse(landing.GetComponent<Renderer>().enabled,
                "A collision-only wall must not produce a shard with an invented finish.");
            Assert.IsFalse(physics.Raycast(Vector3.back*7,Vector3.forward,out _,10,1<<3),
                "A shot through the center of the opening should clear the new step.");

            var fighter=new GameObject("Test fighter");
            fighter.transform.SetParent(root.transform,false);
            fighter.tag="Player";
            fighter.transform.position=landing.position+Vector3.up*2;
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Items/Models & Prefabs/Player.prefab");
            var capsule=fighter.AddComponent<CapsuleCollider>();
            var original=prefab.GetComponent<CapsuleCollider>();
            capsule.height=original.height;
            capsule.radius=original.radius;
            var body=fighter.AddComponent<Rigidbody>();
            body.mass=prefab.GetComponent<Rigidbody>().mass;
            body.constraints=RigidbodyConstraints.FreezeRotation;
            body.useGravity=true;
            Physics.SyncTransforms();
            for(int i=0;i<65;i++) physics.Simulate(0.02f);
            Assert.Less(body.position.y,landing.position.y-1,"Settled rubble blocked the capsule");
            Assert.IsFalse(physics.Raycast(body.position+Vector3.up*12,Vector3.down,out _,20,1<<3));
            Assert.AreEqual("Debris",LayerMask.LayerToName(collider.gameObject.layer));
            var shield=new CityChunkState{origin=Vector3.right*100,size=Vector3.one*2,
                rotation=Quaternion.identity,motion=CityChunkMotion.Shield};
            int cap=Resources.Load<CityFractureTuning>("Boundary/CityFractureTuning").activePlatforms;
            for(int i=1;i<cap;i++) replayChunk.Invoke(world,new object[]{i,shield,false,1d});
            Assert.AreEqual(-1,allocate.Invoke(world,new object[]{shard.startedAt+1,0}),
                "Fresh hero platforms and orbiting shields should both survive pool pressure.");
            Assert.AreEqual(0,allocate.Invoke(world,new object[]{shard.startedAt+21,0}),
                "Pool reuse must preserve orbiting shields.");
        }
        finally
        {
            UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
        }
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [Test]
    public void BlackoutDimsTheActualTowerAndRestoresItOnTheReplicatedClock()
    {
        if (SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
            Assert.Ignore("Visual verification requires a graphical editor.");
        var city=new GameObject("Blackout render verification");
        var cameraObject=new GameObject("Blackout probe camera");
        var camera=cameraObject.AddComponent<Camera>();
        var rt=RenderTexture.GetTemporary(96,96,24,RenderTextureFormat.DefaultHDR);
        var image=new Texture2D(96,96,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;
        try
        {
            city.transform.position=Vector3.up*5100;
            city.AddComponent<BoundarySkyline>().Build(true);
            var tower=city.transform.Find("Cyan Tower");
            var station=city.transform.Find("Magenta Sphere Station");
            var world=city.GetComponent<CityFractureWorld>();
            var glass=System.Array.Find(tower.GetComponentsInChildren<MeshRenderer>(),r=>
                r.sharedMaterial.shader.name=="Boundary/Metropolis Glass");
            Assert.IsNotNull(glass);
            var block=new MaterialPropertyBlock();
            float Blackout(Renderer renderer) { renderer.GetPropertyBlock(block); return block.GetFloat("_Blackout"); }
            camera.enabled=false;
            camera.fieldOfView=38;
            cameraObject.transform.position=tower.TransformPoint(new Vector3(0,47,30));
            cameraObject.transform.LookAt(tower.TransformPoint(new Vector3(0,47,0)));
            camera.targetTexture=rt;
            float Brightness()
            {
                camera.Render();
                RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,96,96),0,0);
                image.Apply();
                var px=image.GetPixels32();
                float energy=0;
                for (int y=32;y<64;y++) for(int x=32;x<64;x++)
                    energy+=px[y*96+x].g+px[y*96+x].b;
                return energy/(32*32*510);
            }
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var apply=typeof(CityFractureWorld).GetMethod("ApplyBlackout",flags);
            var expire=typeof(CityFractureWorld).GetMethod("ExpireBlackouts",flags);
            float lit=Brightness();
            apply.Invoke(world,new object[]{1,108d,100d});
            Assert.AreEqual(1f,Blackout(tower.GetComponent<Renderer>()));
            Assert.AreEqual(1f,Blackout(glass));
            Assert.AreEqual(0f,Blackout(station.GetComponent<Renderer>()));
            float dark=Brightness();
            Assert.That(dark,Is.LessThan(lit*0.75f),"The cyan core must visibly dim under blackout.");
            expire.Invoke(world,new object[]{107.99d});
            Assert.AreEqual(1f,Blackout(glass));
            expire.Invoke(world,new object[]{108d});
            Assert.AreEqual(0f,Blackout(glass));
            Assert.That(Brightness(),Is.EqualTo(lit).Within(0.025f));
        }
        finally
        {
            camera.targetTexture=null;
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(city);
        }
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator PurrNetTransportsAPanelAndChunkSnapshot()
    {
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
            UnityEditor.SceneManagement.NewSceneMode.Single);
        yield return new UnityEngine.TestTools.EnterPlayMode();
        // This fixture does not start a host. Register the generated serializers just
        // as an initializing NetworkManager would before writing either snapshot.
        PurrNet.NetworkManager.CallAllRegisters();
        Assert.IsTrue(PurrNet.Packing.Packer<bool>.HasPacker(),"PurrNet did not register its boolean codec.");
        Assert.IsTrue(PurrNet.Packing.Packer<CityPanelState>.HasPacker(),"Missing generated panel codec.");
        Assert.IsTrue(PurrNet.Packing.Packer<CityChunkState>.HasPacker(),"Missing generated debris codec.");
        using (var wire=PurrNet.Packing.BitPackerPool.Get())
        {
            var sent=new CityChunkState {motion=CityChunkMotion.Shield,aim=Vector3.forward,
                origin=new Vector3(2,3,5),size=Vector3.one*2,velocity=Vector3.up*25,
                rotation=Quaternion.Euler(0,30,0),seed=27,startedAt=1234.25};
            var wall=new CityPanelState {broken=true,strain=1,impulse=Vector3.forward*42,changedAt=1234.25};
            PurrNet.Packing.Packer<CityPanelState>.Write(wire,wall);
            PurrNet.Packing.Packer<CityChunkState>.Write(wire,sent);
            wire.ResetPositionAndMode(true);
            CityPanelState receivedWall=default;
            CityChunkState received=default;
            PurrNet.Packing.Packer<CityPanelState>.Read(wire,ref receivedWall);
            PurrNet.Packing.Packer<CityChunkState>.Read(wire,ref received);
            Assert.IsTrue(receivedWall.broken);
            Assert.AreEqual(wall.impulse,receivedWall.impulse);
            Assert.AreEqual(sent.motion,received.motion);
            Assert.AreEqual(sent.startedAt,received.startedAt);
            Assert.AreEqual(sent.seed,received.seed);
            Assert.AreEqual(sent.origin,received.origin);
            Assert.AreEqual(sent.velocity,received.velocity);
        }
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

#if !BOUNDARY_LEGACY_STADIUM
    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator CompactFractureEventDecodesIdenticallyForTwoObservers()
    {
        yield return new UnityEngine.TestTools.EnterPlayMode();
        PurrNet.NetworkManager.CallAllRegisters();
        var sent = new CityFractureEvent
        {
            ModuleID = 117,
            ImpactPoint = new Vector3(2f, 3f, 5f),
            ForceVector = new Vector3(-5f, 8f, 13f),
            RandomSeed = 61499
        };
        using (var wire = PurrNet.Packing.BitPackerPool.Get())
        {
            PurrNet.Packing.Packer<CityFractureEvent>.Write(wire, sent);
            for (int observer = 0; observer < 2; observer++)
            {
                wire.ResetPositionAndMode(true);
                CityFractureEvent received = default;
                PurrNet.Packing.Packer<CityFractureEvent>.Read(wire, ref received);
                Assert.AreEqual(sent.ModuleID, received.ModuleID);
                Assert.AreEqual(sent.ImpactPoint, received.ImpactPoint);
                Assert.AreEqual(sent.ForceVector, received.ForceVector);
                Assert.AreEqual(sent.RandomSeed, received.RandomSeed);
                Assert.AreEqual(sent.BurstRotation, received.BurstRotation);
            }
        }
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }
#endif

    [Test]
    public void LateStateRemovesCollisionRestoresPlatformAndReusesPoolSlot()
    {
        var root=new GameObject("Fracture replay");
        try
        {
            var world=root.AddComponent<CityFractureWorld>();
            var cell=new GameObject("Wall cell");
            cell.transform.SetParent(root.transform,false);
            var col=cell.AddComponent<BoxCollider>();
            world.RegisterPanel(0,col,null);
            world.CompleteRegistration(false);
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            MethodInfo replayPanel=typeof(CityFractureWorld).GetMethod("ApplyPanel",flags);
            MethodInfo replayChunk=typeof(CityFractureWorld).GetMethod("ApplyChunk",flags);
            replayPanel.Invoke(world,new object[]{0,new CityPanelState {broken=true,changedAt=0.3},false,12d});
            Assert.IsFalse(col.enabled);
            var seed=new CityChunkState{origin=new Vector3(5,7,11),velocity=Vector3.right*20,
                rotation=Quaternion.identity,size=new Vector3(3,.4f,2),startedAt=0.3,seed=0};
            replayChunk.Invoke(world,new object[]{4,seed,false,12d});
            Transform pool=root.transform.Find("Stasis debris pool");
            Transform slot=pool.GetChild(4);
            Assert.AreEqual(CityFractureRules.ChunkCap,pool.childCount);
            Assert.IsTrue(slot.gameObject.activeSelf && slot.GetComponent<Rigidbody>().isKinematic);
            Assert.IsFalse(slot.GetComponent<Collider>().isTrigger);
            CityFractureRules.Pose(seed,12,Vector3.zero,out var expected,out _);
            if (ColiseumMap.Selected)
            {
                float elapsed=(float)(12-seed.startedAt);
                expected=seed.origin+seed.velocity*elapsed+Physics.gravity*(.82f*.5f*elapsed*elapsed);
            }
            Assert.That(Vector3.Distance(slot.position,expected),Is.LessThan(0.001f));
            seed.origin=Vector3.left*40;
            seed.velocity=Vector3.zero;
            replayChunk.Invoke(world,new object[]{4,seed,false,13d});
            Assert.AreSame(slot,pool.GetChild(4));
            Assert.Less(slot.position.x,0);
            typeof(CityFractureWorld).GetMethod("ResetChunks",flags).Invoke(world,null);
            typeof(CityFractureWorld).GetMethod("ResetPanels",flags).Invoke(world,null);
            Assert.IsFalse(slot.gameObject.activeSelf);
            Assert.IsTrue(col.enabled);
        }
        finally { Object.DestroyImmediate(root); }
    }
#endif
}
