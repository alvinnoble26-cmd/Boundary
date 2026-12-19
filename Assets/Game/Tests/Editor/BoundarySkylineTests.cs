using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public sealed class BoundarySkylineTests
{
    private GameObject city;

    private BoundarySkyline Build(bool visuals)
    {
        city=new GameObject("Alien metropolis test");
        city.transform.position=Vector3.up*5000;
        var skyline=city.AddComponent<BoundarySkyline>();
        skyline.Build(visuals);
        Physics.SyncTransforms();
        return skyline;
    }

    [UnityEngine.TestTools.UnityTearDown]
    public System.Collections.IEnumerator TearDown()
    {
        if(city!=null) Object.DestroyImmediate(city);
        if(Application.isPlaying) yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [Test]
    public void CrossingLipsArePairedAndSixUnitsApart()
    {
        Build(false);
        Assert.That(Mathf.Pow(BoundarySkyline.Radius/106,2),Is.EqualTo(5).Within(0.0001f));
        var pairs=new Dictionary<Vector3Int,int>();
        GameObject prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Items/Models & Prefabs/Player.prefab");
        int count=0;
        foreach(BoxCollider box in city.GetComponentsInChildren<BoxCollider>())
        {
            if(box.name!="Jump landing") continue;
            Transform t=box.transform;
            Vector3 edge=t.TransformPoint(new Vector3(0,0.5f,0.5f));
            Vector3 middle=edge+t.forward*3;
            var key=Vector3Int.RoundToInt(middle*100);
            pairs.TryGetValue(key,out int hits);
            pairs[key]=hits+1;
            if(hits==1)
            {
                Vector3 start=edge-t.forward*2,end=edge+t.forward*8;
                bool Clear(float lateral)
                {
                    Vector3 offset=t.right*lateral;
                    return ClearsJumpArc(start+offset,end+offset,prefab,false) &&
                        ClearsJumpArc(end+offset,start+offset,prefab,false);
                }
                Assert.IsTrue(Clear(0) || Clear(-1.25f) || Clear(1.25f),
                    t.parent.parent.name+" has no reciprocal jumpable passage at "+middle);
            }
            count++;
        }
        // Three streets of 6, 12 and 18 halls. Each noncentral hall has two
        // crossings, each with a landing at both ends.
        Assert.That(count,Is.EqualTo(36*2*2));
        foreach(int countAtMidpoint in pairs.Values) Assert.That(countAtMidpoint,Is.EqualTo(2));
        Assert.That(6,Is.LessThan(0.5f*23.4f*2f*(17f/1.3f)/25f));
    }

    [Test]
    public void FullSizePlayersCanWalkEveryStairAndPassThroughEveryHall()
    {
        Build(false);
        const float radius=0.5f*PlayerMovement.CharacterScale;
        float height=2*PlayerMovement.StandingCenterHeight;
        int stairs=0, halls=0;
        foreach (Transform hall in city.transform)
        {
            if (hall.Find("Lower skyway")==null || hall.Find("Atrium ramp")==null) continue;
            halls++;
            foreach (var box in hall.GetComponentsInChildren<BoxCollider>())
            {
                if (box.name!="Atrium ramp") continue;
                stairs++;
                var slope=box.transform;
                float cosine=Vector3.Dot(slope.up,Vector3.up);
                Assert.Greater(cosine,Mathf.Cos(25*Mathf.Deg2Rad));
                for (int i=0; i<=20; i++)
                {
                    Vector3 foot=slope.TransformPoint(new Vector3(0,0.5f,i/20f-0.5f));
                    if (i==0 || i==20)
                        foot+=hall.forward*(i==0 ? -1.5f : 1.5f);
                    Assert.IsTrue(Physics.Raycast(foot+Vector3.up*0.35f,Vector3.down,out var hit,0.42f,1<<3));
                    Assert.AreEqual(i==0 || i==20 ? "Stair landing" : "Atrium ramp",hit.collider.name);
                    Assert.IsFalse(Physics.CheckCapsule(foot+Vector3.up*(radius/cosine+0.05f),
                        foot+Vector3.up*(height-radius),radius,1<<3),hall.name+" stair headroom");
                }
            }
            foreach (float floor in new[]{-14f,-6f,0f,6f})
            {
                Vector3 left=hall.TransformPoint(new Vector3(-13,floor,-11.5f));
                Vector3 bottom=left+Vector3.up*(radius+0.06f);
                Assert.IsFalse(Physics.CapsuleCast(bottom,left+Vector3.up*(height-radius),radius,
                    hall.right,26f,1<<3),"Left and right doorways must admit the full player.");
                Vector3 rear=hall.TransformPoint(new Vector3(0,floor,-18.25f));
                Assert.IsFalse(Physics.CapsuleCast(rear+Vector3.up*(radius+0.06f),
                    rear+Vector3.up*(height-radius),radius,hall.forward,12f,1<<3),"Rear door clearance");
                for(int x=-13; x<=13; x++)
                    Assert.IsTrue(Physics.Raycast(left+hall.right*(x+13)+Vector3.up,Vector3.down,1.1f,1<<3),
                        "Both side doors need continuous floor.");
            }
        }
        Assert.AreEqual(7,halls);
        Assert.AreEqual(21,stairs);
    }

    [Test]
    public void GalleryWellAndRoomsSupportAnInterception()
    {
        Build(false);
        Vector3 origin=city.transform.position;
        foreach(int sign in new[]{-1,1})
        {
            Vector3 spawn=BoundarySkyline.RecoveryLanding(Vector3.right*sign*38);
            Assert.IsTrue(Physics.Raycast(origin+spawn,Vector3.down,out RaycastHit floor,2,1<<3));
            Assert.AreEqual("Outer balcony",floor.collider.name);
        }
        Assert.IsFalse(Physics.Raycast(origin+Vector3.up,Vector3.down,5,1<<3),"Main light well must be open.");
        Assert.IsFalse(Physics.Raycast(origin+new Vector3(-6,1.5f,-4),Vector3.right,12,1<<3),"Through-room sightline.");
        Assert.IsTrue(Physics.Raycast(origin+new Vector3(0,-1,7),Vector3.down,out RaycastHit lower,6,1<<3));
        Assert.That(lower.point.y-origin.y,Is.EqualTo(-6).Within(0.01f));
        Assert.IsNotNull(city.transform.Find("Orange Terminus/Bridge hinge/Long Orange Skybridge/Flux coupling"));
        Assert.IsEmpty(city.GetComponentsInChildren<Renderer>());
    }

    [Test]
    public void SolidTowersAllowAimedShotsOnOneFlankAndProtectTheOther()
    {
        Build(false);
        GameObject prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Items/Models & Prefabs/Player.prefab");
        var body=prefab.GetComponent<CapsuleCollider>();
        float radius=body.radius*PlayerMovement.CharacterScale;
        float settledCenter=body.height*PlayerMovement.CharacterScale*0.5f;
        int tested=0;
        for(int index=2;index<37;index++)
        {
            Transform tower=city.transform.Find("Sector "+index);
            if(tower==null || tower.Find("Structural hull cell")==null) continue;
            tested++;
            Vector3 axis=index%2==0 ? tower.right : tower.forward;
            Vector3 across=index%2==0 ? tower.forward : tower.right;
            Vector3 slit=tower.position-axis*8-across*2.5f;
            foreach(float standing in new[]{settledCenter,PlayerMovement.StandingCenterHeight})
            {
                Vector3 shot=BullseyeAbility.TargetCenter(slit+Vector3.up*standing);
                Assert.IsFalse(Physics.SphereCast(shot,BullseyeAbility.ProjectileRadius,axis,out _,16,1<<3),
                    tower.name+" must pass a Bullseye at its actual target height.");
                Assert.IsTrue(Physics.Raycast(shot+across*5,axis,out var cover,16,1<<3));
                Assert.AreEqual("Structural hull cell",cover.collider.name);
            }
            Assert.IsTrue(Physics.SphereCast(slit+Vector3.up*2.005f,radius,axis,out _,16,1<<3),
                tower.name+" must remain a solid pillar for a player.");
        }
        Assert.AreEqual(30,tested);
    }

    [Test]
    public void AllAtriumsProvideWalkableShortcutsAndAlternateDropCatches()
    {
        Build(false);
        int halls=0;
        foreach(Transform hall in city.transform)
        {
            if(hall.Find("Atrium ramp")==null) continue;
            halls++;
            foreach(float floor in new[]{-14f,-6f,0f,6f})
            {
                float z=floor==-14 || floor==0 ? 3.6f : -3.6f;
                AssertFootRoute(hall,new Vector3(-7,floor,z),new Vector3(7,floor,z));
                if(floor==-14) continue;
                Vector3 drop=hall.TransformPoint(new Vector3(1,floor+0.1f,-z));
                Assert.IsTrue(Physics.Raycast(drop,Vector3.down,out var lower,9,1<<3),hall.name);
                Assert.AreEqual("Atrium crosswalk",lower.collider.name);
                Assert.That(lower.distance,Is.EqualTo(floor==-6 ? 8.1f : 6.1f).Within(0.01f));
            }
            Assert.IsFalse(Physics.Raycast(hall.position+Vector3.up*6.1f,Vector3.down,20.3f,1<<3),
                hall.name+" keeps a clear vertical well through all four floors.");
        }
        Assert.AreEqual(7,halls);
    }

    [Test]
    public void BothTerminalsOfferAContinuousSprintFromTheCityCrossingToTheDock()
    {
        Build(false);
        foreach(bool west in new[]{false,true})
        {
            Transform terminal=city.transform.Find(west ? "Orange Terminus" : "Cyan Tower");
            float x=west ? 16.5f : -16.5f;
            float z=west ? -11.5f : 12.5f;
            Vector3 bend=new Vector3(x,0,z),inside=new Vector3(0,0,z);
            AssertFootRoute(terminal,new Vector3(x,0,0),bend);
            AssertFootRoute(terminal,bend,inside);
            AssertFootRoute(terminal,inside,new Vector3(0,0,west ? -21.7f : 21.7f));
        }
    }

    private static void AssertFootRoute(Transform basis,Vector3 localStart,Vector3 localEnd)
    {
        Vector3 start=basis.TransformPoint(localStart),end=basis.TransformPoint(localEnd);
        Vector3 path=end-start;
        const float radius=0.5f*PlayerMovement.CharacterScale;
        Assert.IsFalse(Physics.CapsuleCast(start+Vector3.up*(radius+0.06f),
            start+Vector3.up*(2*PlayerMovement.StandingCenterHeight-radius),radius,path.normalized,
            path.magnitude,1<<3),basis.name+" route headroom "+localStart+" to "+localEnd);
        for(int i=0;i<=24;i++)
            Assert.IsTrue(Physics.Raycast(Vector3.Lerp(start,end,i/24f)+Vector3.up*0.22f,
                Vector3.down,0.33f,1<<3),basis.name+" route support "+localStart+" to "+localEnd);
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator FighterCanCatchBothHubLedgesAndJumpBackToTheDockBeforeErosion()
    {
        yield return new UnityEngine.TestTools.EnterPlayMode();
        Scene scene=SceneManager.CreateScene("Magenta interchange recovery physics",
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        try
        {
            var root=new GameObject("Recovery city");
            SceneManager.MoveGameObjectToScene(root,scene);
            var skyline=root.AddComponent<BoundarySkyline>();
            skyline.Build(false);
            var physics=scene.GetPhysicsScene();
            GameObject prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Items/Models & Prefabs/Player.prefab");
            var sourceBody=prefab.GetComponent<Rigidbody>();
            var sourceCapsule=prefab.GetComponent<CapsuleCollider>();
            var fighter=new GameObject("Unassisted player capsule");
            SceneManager.MoveGameObjectToScene(fighter,scene);
            var capsule=fighter.AddComponent<CapsuleCollider>();
            capsule.radius=sourceCapsule.radius*PlayerMovement.CharacterScale;
            capsule.height=sourceCapsule.height*PlayerMovement.CharacterScale;
            var body=fighter.AddComponent<Rigidbody>();
            body.mass=sourceBody.mass;
            body.linearDamping=sourceBody.linearDamping;
            body.constraints=RigidbodyConstraints.FreezeRotation;
            float jump=prefab.GetComponent<PlayerMovement>().jumpForce;
            float dt=Time.fixedDeltaTime;
            Physics.SyncTransforms();
            void StepTo(Vector3 target,int ticks)
            {
                for(int tick=0;tick<ticks;tick++)
                {
                    Vector3 horizontal=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(target-body.position,Vector3.up)/dt,6.5f);
                    body.linearVelocity=horizontal+Vector3.up*body.linearVelocity.y;
                    physics.Simulate(dt);
                }
            }
            void OnSurface(string name)
            {
                Assert.IsTrue(physics.Raycast(body.position,Vector3.down,out var ground,capsule.height/2+0.15f,1<<3),
                    "Unsupported capsule at "+body.position);
                Assert.AreEqual(name,ground.collider.name);
                Assert.That(Mathf.Abs(body.linearVelocity.y),Is.LessThan(0.3f));
            }
            foreach(int side in new[]{-1,1})
            {
                float z=side*21.3f;
                Vector3 ledge=new Vector3(-side*7.65f,0,side*28.5f);
                Vector3 step=new Vector3(-side*7.65f,0,side*23.6f);
                body.position=ledge+Vector3.up*3;
                body.linearVelocity=Vector3.down*3;
                StepTo(ledge,80);
                OnSurface("Dock rescue ledge");
                body.AddForce(Vector3.up*jump,ForceMode.Impulse);
                StepTo(step,65);
                OnSurface("Dock return step");
                body.AddForce(Vector3.up*jump,ForceMode.Impulse);
                StepTo(new Vector3(-side*3.2f,0,z),65);
                OnSurface("Interchange dock");
                Assert.IsFalse(physics.Raycast(new Vector3(-side*11.5f,-3.5f,side*28.5f),Vector3.down,out _,2,1<<3),
                    "Missing the marked ledge must still leave open air.");
                // FinTop is 1.6m: a lengthwise shot at 1.5m correctly strikes
                // the boarding fin. Test above that fin and through the open side.
                if(side>0)
                {
                    Assert.IsTrue(physics.Raycast(new Vector3(-7,1.5f,25.5f),Vector3.right,out var fin,14,1<<3));
                    Assert.AreEqual("Boarding fin",fin.collider.name);
                }
                bool blocked=physics.Raycast(new Vector3(-7,2.1f,side*25.5f),Vector3.right,out var shot,14,1<<3);
                Assert.IsFalse(blocked,"A shot above the boarding fin hit "+(blocked ? shot.collider.name : ""));
                blocked=physics.Raycast(new Vector3(0,1.5f,side*25.5f-4),Vector3.forward,out shot,8,1<<3);
                Assert.IsFalse(blocked,"A shot through the open side hit "+(blocked ? shot.collider.name : ""));
            }
            var apply=typeof(BoundarySkyline).GetMethod("ApplyErosion",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            apply.Invoke(skyline,new object[]{2f});
            Physics.SyncTransforms();
            foreach(int side in new[]{-1,1})
            {
                float z=side*21.3f;
                Assert.IsFalse(physics.Raycast(new Vector3(-side*7.65f,-3.5f,side*28.5f),Vector3.down,out _,1,1<<3));
                Assert.IsFalse(physics.Raycast(new Vector3(-side*7.65f,-1.5f,side*23.6f),Vector3.down,out _,1,1<<3));
                Assert.IsTrue(physics.Raycast(new Vector3(-side*3.2f,1,z),Vector3.down,out var dock,1.2f,1<<3));
                Assert.AreEqual("Interchange dock",dock.collider.name);
            }
        }
        finally { SceneManager.UnloadSceneAsync(scene); }
        yield return null;
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [Test]
    public void OrdinaryAndSlideJumpsClearTheWestCrossingWithOrWithoutTheSkybridge()
    {
        Build(false);
        Transform hub=city.transform.Find("Magenta Sphere Station"),west=city.transform.Find("Orange Terminus");
        Vector3 direction=(west.position-hub.position).normalized;
        Vector3 Lip(Transform station,Vector3 toward)
        {
            foreach(BoxCollider c in station.GetComponentsInChildren<BoxCollider>())
                if(c.name=="Jump landing" && Vector3.Dot(c.transform.forward,toward)>0.9999f)
                    return c.transform.TransformPoint(new Vector3(0,0.5f,0.5f));
            throw new AssertionException("Missing "+station.name+" west crossing.");
        }
        Vector3 lipA=Lip(hub,direction),lipB=Lip(west,-direction);
        Assert.That(Vector3.Distance(lipA,lipB),Is.EqualTo(6).Within(0.01f));
        Vector3 bridgeAxis=(hub.position+west.position)*0.5f;
        Vector3 shift=Vector3.ProjectOnPlane((lipA+lipB)*0.5f-bridgeAxis,Vector3.up);
        Assert.That(shift.magnitude,Is.EqualTo(8).Within(0.01f));
        Assert.IsTrue(Physics.Raycast(bridgeAxis+Vector3.up,Vector3.up,out var ceiling,8,1<<3));
        Assert.AreEqual("Maglev span",ceiling.collider.name);

        GameObject prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Items/Models & Prefabs/Player.prefab");
        Vector3 launch=lipA-direction*2,land=lipB+direction*2;
        Assert.IsFalse(ClearsJumpArc(launch-shift,land-shift,prefab,true),"Boosted jump clips the old on-axis bridge.");
        for(int intact=1;intact>=0;intact--)
        {
            west.Find("Bridge hinge/Long Orange Skybridge").gameObject.SetActive(intact==1);
            Physics.SyncTransforms();
            foreach(bool boosted in new[]{false,true})
            {
                Assert.IsTrue(ClearsJumpArc(launch,land,prefab,boosted),"Westbound jump arc.");
                Assert.IsTrue(ClearsJumpArc(land,launch,prefab,boosted),"Eastbound jump arc.");
            }
            foreach(Vector3 foot in new[]{launch,land})
                Assert.IsTrue(Physics.Raycast(foot+Vector3.up*0.2f,Vector3.down,0.25f,1<<3),"Approach must be supported.");
        }
    }

    private static bool ClearsJumpArc(Vector3 start,Vector3 end,GameObject prefab,bool boosted)
    {
        Rigidbody body=prefab.GetComponent<Rigidbody>();
        CapsuleCollider capsule=prefab.GetComponent<CapsuleCollider>();
        float radius=capsule.radius*PlayerMovement.CharacterScale;
        float height=capsule.height*PlayerMovement.CharacterScale;
        float jump=prefab.GetComponent<PlayerMovement>().jumpForce;
        float speed=boosted ? SlideAbility.CalculateSlideJumpVelocity(Vector3.zero,jump,Vector3.zero).y : jump/body.mass;
        var samples=new List<float>{0};
        float y=0,dt=Time.fixedDeltaTime;
        do
        {
            speed=(speed+Physics.gravity.y*dt)*Mathf.Max(0,1-body.linearDamping*dt);
            y+=speed*dt;
            samples.Add(Mathf.Max(0,y));
        } while(y>0 && samples.Count<250);
        Assert.That(samples.Count,Is.InRange(3,249));
        Assert.LessOrEqual(Vector3.Distance(start,end)/(dt*(samples.Count-1)),prefab.GetComponent<PlayerMovement>().maxSpeed);
        for(int i=0;i<samples.Count;i++)
        {
            Vector3 foot=Vector3.Lerp(start,end,(float)i/(samples.Count-1))+Vector3.up*(samples[i]+0.07f);
            if(Physics.CheckCapsule(foot+Vector3.up*radius,foot+Vector3.up*(height-radius),radius,1<<3))
                return false;
        }
        return true;
    }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM
    [Test]
    public void GlassAndCrosswalkSnapshotsOpenRealHolesAndLeaveAFlankingRoute()
    {
        Build(false);
        Transform hall=city.transform.Find("Magenta Sphere Station");
        CityFractureWorld fracture=city.GetComponent<CityFractureWorld>();
        Vector3 foot=hall.TransformPoint(new Vector3(-2.5f,0,3.6f));
        Vector3 shooter=hall.TransformPoint(new Vector3(5.15f,2.2f,-18.4f));
        Assert.IsTrue(Physics.Raycast(foot+Vector3.up,Vector3.down,out var floor,1.1f,1<<3));
        Assert.IsTrue(Physics.Raycast(shooter,hall.forward,out var pane,4,1<<3));
        Assert.AreEqual("Atrium crosswalk",floor.collider.name);
        Assert.AreEqual("Breakable pressure glass",pane.collider.name);
        SetSnapshotBroken(fracture,floor.collider,true);
        SetSnapshotBroken(fracture,pane.collider,true);
        Physics.SyncTransforms();
        Assert.IsFalse(Physics.Raycast(foot+Vector3.up,Vector3.down,6.95f,1<<3),"No backing mesh collision.");
        Assert.IsFalse(Physics.Raycast(shooter,hall.forward,4,1<<3),"The opening must pass shots.");
        AssertFootRoute(hall,new Vector3(5.15f,0,-18.4f),new Vector3(5.15f,0,-14));
        AssertFootRoute(hall,new Vector3(-7,0,7),new Vector3(7,0,7));
        SetSnapshotBroken(fracture,floor.collider,false);
        SetSnapshotBroken(fracture,pane.collider,false);
        Assert.IsTrue(Physics.Raycast(foot+Vector3.up,Vector3.down,1.1f,1<<3));
        Assert.IsTrue(Physics.Raycast(shooter,hall.forward,4,1<<3));
    }

    private static void SetSnapshotBroken(CityFractureWorld world,Collider target,bool broken)
    {
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var cells=(System.Collections.IList)typeof(CityFractureWorld).GetField("panels",flags).GetValue(world);
        var box=cells[0].GetType().GetField("box",flags);
        for(int id=0;id<cells.Count;id++)
        {
            if((Collider)box.GetValue(cells[id])!=target) continue;
            typeof(CityFractureWorld).GetMethod("ApplyPanel",flags).Invoke(world,new object[]
                {id,new CityPanelState {broken=broken,strain=broken ? 1f : 0f},false,10d});
            return;
        }
        Assert.Fail(target.name+" was not registered with the fracture world.");
    }
#endif

    [Test]
    public void VisualBuildUsesBatchedSupportedMaterialsAndCollisionFreeCeiling()
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) Assert.Ignore("Graphical editor required.");
        Build(true);
        var shader=Resources.Load<Shader>("Boundary/Skyline");
        Assert.IsNotNull(shader);
        Assert.IsTrue(shader.isSupported);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
        var distant=city.transform.Find("Distant orbital spires");
        Assert.IsNotNull(distant);
        Assert.IsEmpty(distant.GetComponentsInChildren<Collider>());
        Assert.AreEqual(12,distant.GetComponentsInChildren<Renderer>().Length);
        var shaderGlass=Resources.Load<Shader>("Boundary/MetropolisGlass");
        Assert.IsTrue(shaderGlass.isSupported);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shaderGlass));
        var pane=city.transform.Find("Magenta Sphere Station/Breakable pressure glass").GetComponent<MeshRenderer>();
        Assert.AreSame(shaderGlass,pane.sharedMaterial.shader);
        var hull=city.transform.Find("Sector 2/Structural hull cell");
        Assert.AreSame(hull.GetComponent<MeshFilter>().sharedMesh,
            city.transform.Find("Sector 3/Structural hull cell").GetComponent<MeshFilter>().sharedMesh);
        float corner=float.PositiveInfinity;
        Vector3 colliderCorner=hull.TransformPoint(Vector3.one*0.5f);
        foreach(Vector3 vertex in hull.GetComponent<MeshFilter>().sharedMesh.vertices)
            corner=Mathf.Min(corner,Vector3.Distance(hull.TransformPoint(vertex),colliderCorner));
        Assert.Less(corner,0.08f,"An intact cell's visible edge must meet its collision corner.");
        foreach(var r in city.GetComponentsInChildren<MeshRenderer>())
            Assert.IsTrue(r.sharedMaterial.shader.isSupported,r.name);
        RenderView("Overview",new Vector3(0,92,-119),new Vector3(3,35,0),59);
        RenderView("Transit",new Vector3(-47,17,-65),new Vector3(19,17,0));
        RenderView("Interchange",new Vector3(-8,2,-13),new Vector3(58,11,12));
    }

    [Test]
    public void SkylineHasThreeDistinctLandmarksAndSolidExteriorSectors()
    {
        Build(false);
        Assert.IsNotNull(city.transform.Find("Cyan Tower/Atrium ramp"));
        Assert.IsNotNull(city.transform.Find("Magenta Sphere Station/Atrium ramp"));
        Assert.IsNotNull(city.transform.Find("Orange Terminus/Bridge hinge/Long Orange Skybridge/Maglev span"));
        Assert.IsNotNull(city.transform.Find("Sector 2/Suspended basalt raft"));
        Assert.IsNull(city.transform.Find("Sector 2/Atrium ramp"));
        Transform pillar=city.transform.Find("Sector 2");
        Assert.IsTrue(Physics.CheckSphere(pillar.TransformPoint(new Vector3(0,2,0)),0.25f,1<<3));
        Assert.GreaterOrEqual(city.GetComponentsInChildren<BoundarySkylinePad>().Length,6);
    }

    // Keep the actual Metal frames in Unity's temporary cache for art review.
    private void RenderView(string label,Vector3 eye,Vector3 target,float fov=74)
    {
        var cameraObject=new GameObject("Lantern city review camera");
        var camera=cameraObject.AddComponent<Camera>();
        var rt=RenderTexture.GetTemporary(960,540,24,RenderTextureFormat.DefaultHDR);
        var texture=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;
        try
        {
            camera.enabled=false;
            cameraObject.transform.position=city.transform.position+eye;
            cameraObject.transform.LookAt(city.transform.position+target);
            camera.fieldOfView=fov;
            camera.targetTexture=rt;
            var urp=cameraObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing=true;
            camera.Render();
            RenderTexture.active=rt;
            texture.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            texture.Apply();
            int illuminated=0,magenta=0;
            foreach(Color32 pixel in texture.GetPixels32())
            {
                if(pixel.b>100 && pixel.b>pixel.r*1.16f || pixel.r>110 && pixel.r>pixel.g*1.3f) illuminated++;
                if(pixel.r>251 && pixel.b>251 && pixel.g<5) magenta++;
            }
            string path=System.IO.Path.Combine(Application.temporaryCachePath,"Metropolis"+label+".png");
            System.IO.File.WriteAllBytes(path,texture.EncodeToPNG());
            Assert.Greater(illuminated,rt.width*rt.height/120,label+" lacks visible city and sky lighting.");
            Assert.Less(magenta,rt.width*rt.height/125,label+" contains error-shader surfaces.");
        }
        finally
        {
            camera.targetTexture=null;
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(cameraObject);
        }
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator InstalledCityReleasesAndRestoresOneCrossing()
    {
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
        yield return new UnityEngine.TestTools.EnterPlayMode();
        var scene=UnityEngine.SceneManagement.SceneManager.CreateScene("Alien skybridge verification");
        ColiseumMap.PreviousMetropolisFixture = true;
        try
        {
            var spawns=new GameObject("Spawn Points");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(spawns,scene);
            foreach (string label in new[]{"Spawn Point 1","Spawn Point 2","CPU Spawn Point"})
            {
                var marker=new GameObject(label);
                marker.tag=label.StartsWith("CPU") ? "CpuSpawnPoint" : "SpawnPoint";
                marker.transform.SetParent(spawns.transform,false);
            }
            BoundarySkyline.Install(scene);
            BoundarySkyline.Install(scene);
            var roots=scene.GetRootGameObjects();
            Assert.AreEqual(2,roots.Length);
            var skyline=System.Array.Find(roots,root=>root.name=="Boundary Skyline");
            Vector3 west=spawns.transform.GetChild(0).position;
            Vector3 east=spawns.transform.GetChild(1).position;
            Assert.That(Vector3.Distance(west,east),Is.EqualTo(33).Within(0.01f));
            Assert.AreEqual(east,spawns.transform.GetChild(2).position);
            Assert.IsFalse(Physics.Linecast(west,east,1<<3));
            foreach (Transform marker in spawns.transform)
            {
                Assert.IsTrue(Physics.Raycast(marker.position,Vector3.down,out var support,2,1<<3));
                Assert.AreEqual("Outer balcony",support.collider.name);
            }
            var span=skyline.transform.Find("Orange Terminus/Bridge hinge/Long Orange Skybridge");
            var coupling=span.Find("Flux coupling").GetComponent<Collider>();
            Assert.IsTrue(BoundarySkyline.TryGetCoupling(coupling,out int id));
            BoundarySkyline.SetBridgeReleased(id);
            BoundarySkyline.SetBridgeReleased(id);
            Assert.IsFalse(coupling.enabled);
            double deadline=Time.realtimeSinceStartupAsDouble+3;
            while(span.gameObject.activeSelf && Time.realtimeSinceStartupAsDouble<deadline)
                yield return null;
            Assert.IsFalse(span.gameObject.activeSelf,"Released span must finish folding after its half-second presentation.");
            BoundarySkyline.RestoreBridges();
            Assert.IsTrue(span.gameObject.activeSelf && coupling.enabled);
            Assert.Less(Quaternion.Angle(Quaternion.identity,span.localRotation),0.01f);
        }
        finally
        {
            ColiseumMap.PreviousMetropolisFixture = false;
            UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
        }
        yield return null;
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [Test]
    public void LowerCrossingsLoseCollisionAsSoonAsTheirGalleryStartsFalling()
    {
        var skyline=Build(false);
        var apply=typeof(BoundarySkyline).GetMethod("ApplyErosion",
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        var bridges=new Dictionary<Collider,Transform>();
        foreach(BoxCollider box in city.GetComponentsInChildren<BoxCollider>())
        {
            if(box.name!="Maglev span" || box.transform.parent.name!="Breakaway crossing") continue;
            bridges.Add(box,box.transform.parent.parent.parent);
        }
        Assert.AreEqual(12,bridges.Count);
        var observed=new HashSet<Collider>();
        for(int step=0;step<=28;step++)
        {
            apply.Invoke(skyline,new object[]{1.14f+step*0.01f});
            foreach(var pair in bridges)
            {
                if(!pair.Value.gameObject.activeSelf || pair.Value.localPosition.y>=-0.05f) continue;
                Assert.IsFalse(pair.Key.enabled,pair.Value.parent.name+" falling maglev deck must stop grounding players.");
                observed.Add(pair.Key);
            }
        }
        Assert.AreEqual(12,observed.Count);
        apply.Invoke(skyline,new object[]{0f});
        Physics.SyncTransforms();
        foreach(Collider bridge in bridges.Keys)
        {
            Assert.IsTrue(bridge.enabled && bridge.gameObject.activeInHierarchy);
            Assert.IsTrue(bridge.Raycast(new Ray(bridge.bounds.center+Vector3.up*1.5f,Vector3.down),out _,2f));
        }
    }

    [Test]
    public void RoundClockRestoresLowerFloorsAndOrdersCollapse()
    {
        Assert.That(BoundarySkyline.ErosionClock(BoundaryPhase.Waiting,30,0),Is.Zero);
        Assert.That(BoundarySkyline.ErosionClock(BoundaryPhase.OuterRing,45,45),Is.EqualTo(0.5f));
        Assert.That(BoundarySkyline.ErosionClock(BoundaryPhase.MiddleRing,40,40),Is.EqualTo(1.5f));
        Assert.That(BoundarySkyline.ErosionClock(BoundaryPhase.InnerRing,1,0),Is.EqualTo(2));
    }
}
