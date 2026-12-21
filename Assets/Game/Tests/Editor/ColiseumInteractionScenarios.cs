#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PurrNet;
using UnityEngine;
using Object=UnityEngine.Object;

public static partial class ColiseumPlayScenarios
{
    private static object Server(object receiver,string method,params object[] args) =>
        receiver.GetType().GetMethod(method,PrivateInstance).Invoke(receiver,args);

    private static (PlayerAbilities kit,PlayerMovement enemy,PlayerAbilities rival) ArrangeFighters(float separation = 8f)
    {
        var cpu = Object.FindFirstObjectByType<BoundaryCpuController>();
        cpu.enabled = false;
        var enemy = cpu.GetComponent<PlayerMovement>();
        var ground=ColiseumGeometry.Polar(165f,188f,47f);
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name="Controlled duel floor";
        floor.tag="Wall"; floor.layer=3;
        floor.transform.position=ground-Vector3.up*0.5f;
        floor.transform.localScale=new Vector3(90,1,90);
        Place(rider,ground);
        Place(enemy,ground + Vector3.forward * separation);
        Physics.SyncTransforms();
        return (rider.GetComponent<PlayerAbilities>(),enemy,enemy.GetComponent<PlayerAbilities>());
    }

    public static IEnumerator PermanentActionsAndIntercept()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Base,AbilityId.Charge,AbilityId.BlackThrow});
        var (kit,enemy,rival)=ArrangeFighters(6);
        var self=rider.GetComponent<BoundaryPlayerState>();
        var foe=enemy.GetComponent<BoundaryPlayerState>();
        yield return new WaitForSeconds(2.2f);
        Vector3 direction=(enemy.transform.position-rider.transform.position).normalized;
        float hp=foe.CurrentHealth;
        Server(kit,"ServerSlice",direction,-1);
        yield return new WaitForSeconds(0.15f);
        Assert.AreEqual(hp-SliceAbility.Damage,foe.CurrentHealth,0.05f,"Unslotted melee");
        Server(kit,"ServerSlice",direction,-1);
        yield return new WaitForSeconds(0.15f);
        Assert.AreEqual(hp-SliceAbility.Damage,foe.CurrentHealth,0.05f,"Cooldown blocks repeated hit");
        Server(kit,"ServerBase",rider.transform.position,0,0);
        Server(kit,"ServerBase",rider.transform.position,0,1);
        Assert.AreEqual(2,Object.FindObjectsByType<CityBaseScreen>(FindObjectsSortMode.None).Length);
        var from=rider.rb.position;
        rider.moveInput = Vector2.up; // Exercise the moving burst, not the stationary flash.
        Server(kit,"ServerActivateAbility",AbilityId.Dash,from,Vector3.forward);
        Assert.IsTrue(rider.GetComponent<DashAbility>().IsActive);
        yield return new WaitForSeconds(0.25f);
        Assert.IsTrue(rider.GetComponent<DashAbility>().IsActive);
        yield return new WaitForSeconds(0.35f);
        Assert.IsFalse(rider.GetComponent<DashAbility>().IsActive);
        Assert.That(Vector3.Distance(from,rider.rb.position),Is.GreaterThan(2f));
        var pad=rider.GetComponent<BlackThrow>();
        int before=(int)typeof(BlackThrow).GetProperty("Charges",PrivateInstance).GetValue(pad);
        Server(kit,"ServerActivateAbility",AbilityId.BlackThrow,rider.transform.position,Vector3.forward);
        Assert.AreEqual(before,typeof(BlackThrow).GetProperty("Charges",PrivateInstance).GetValue(pad));
        Assert.AreEqual(5f, pad.CooldownDuration);
        Server(kit,"ServerActivateAbility",AbilityId.RepelThrow,rider.transform.position,Vector3.forward);
        Assert.IsFalse(self.IsServerInvulnerable, "Retired Parry still grants invulnerability");
        yield return new WaitForSeconds(2.6f);
        Assert.IsEmpty(Object.FindObjectsByType<CityBaseScreen>(FindObjectsSortMode.None));
    }

    public static IEnumerator ForceScaledDebris()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Hollow,AbilityId.Charge});
        var (kit,enemy,rival)=ArrangeFighters();
        yield return new WaitForSeconds(2.2f);
        var match=BoundaryMatchController.Instance;
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var chunks=(SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController).GetField("CityChunks",PrivateInstance).GetValue(match);
        var fighters=rider.GetComponent<BoundaryPlayerState>();
        // Stay within the objective bounds and away from authored roofs. The sliding
        // test is about each fixture's breach, not out-of-bounds reentry.
        var ground=new Vector3(-32,65,-150);
        var deck=GameObject.CreatePrimitive(PrimitiveType.Cube);
        deck.layer=3; deck.tag="Wall";
        deck.transform.position=ground-Vector3.up*.5f;
        deck.transform.localScale=new Vector3(140,1,60);
        var materials=new[]{"Glass","Obsidian","Amber"}.Select(finish=>
            Resources.FindObjectsOfTypeAll<Material>().First(m=>m.name=="Coliseum "+finish)).ToArray();
        var targets=new BoxCollider[4];
        for (int i=0;i<targets.Length;i++)
        {
            var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.layer=3; obj.tag="Wall";
            obj.transform.position=ground+Vector3.right*(i<3 ? i*26 : 12)+Vector3.up*2;
            obj.transform.localScale=i==0 ? new Vector3(4,4,.25f) : new Vector3(4,4,1);
            obj.GetComponent<Renderer>().sharedMaterial=materials[i%3];
            targets[i]=obj.GetComponent<BoxCollider>();
            city.RegisterPanel(0,targets[i],obj.GetComponent<Renderer>());
        }
        Physics.SyncTransforms();
        for (int i=0;i<3;i++)
        {
            var wall=targets[i];
            Place(rider,wall.bounds.center-Vector3.up*2-Vector3.forward*2);
            if(i==2) Server(kit,"ServerActivateAbility",AbilityId.Dash,rider.transform.position,Vector3.forward);
            rider.rb.linearVelocity=Vector3.forward*(i==0 ? 9f : i==1 ? 22f : 48f);
            yield return new WaitForSeconds(.25f);
            Assert.IsTrue(wall.enabled,"Locomotion broke "+wall.name);
            Assert.AreEqual(0,chunks.Count,"Movement created rubble");
            var bounds=wall.bounds;
            Vector3 contactPoint=new Vector3(bounds.center.x,bounds.center.y,bounds.min.z);
            Vector3 point=i==2 ? contactPoint : contactPoint-Vector3.forward*.25f;
            Assert.Greater(match.ServerFracture(i==2 ? CityImpactKind.Hollow : CityImpactKind.Repel,
                point,Vector3.forward,80,fighters),0);
            Assert.IsFalse(wall.enabled);
            Assert.IsTrue(targets[3].enabled,"Far panel shattered");
            bool found=false;
            foreach(var kv in chunks)
            {
                var chunk=city.transform.Find("Stasis debris pool/Debris "+kv.Key);
                if (chunk.GetComponent<Renderer>().sharedMaterial!=materials[i]) continue;
                found=true;
                Assert.AreEqual("Debris",LayerMask.LayerToName(chunk.gameObject.layer));
                Assert.AreEqual(!CityFractureRules.SupportsFighter(kv.Value.size),chunk.GetComponent<Collider>().isTrigger);
                Assert.Greater(Vector3.Dot(kv.Value.velocity,Vector3.forward),0f);
                Assert.IsTrue(kv.Value.size.z<wall.transform.localScale.z);
            }
            Assert.IsTrue(found,"Missing pieces with source finish "+materials[i].name);
            Place(rider,wall.transform.position-Vector3.up*2-Vector3.forward*1.5f);
            // Sustain forward input across the opening, including the regular ground
            // motor's braking between fixed steps. The solver still blocks any collider.
            for(int step=0;step<30 && rider.rb.position.z<=wall.transform.position.z;step++)
            {
                rider.rb.AddForce(Vector3.forward*Mathf.Max(0,9-rider.rb.linearVelocity.z),ForceMode.VelocityChange);
                yield return new WaitForFixedUpdate();
            }
            if(rider.rb.position.z<=wall.transform.position.z)
                Debug.Log("[Breach probe] "+rider.rb.position+" near "+string.Join(",",
                    Physics.OverlapSphere(rider.rb.position,2).Select(c=>c.name)));
            Assert.Greater(rider.rb.position.z,wall.transform.position.z);
            chunks.Clear();
        }
        var far=targets[3];
        var farBounds=far.bounds;
        Vector3 contact=new Vector3(farBounds.center.x,farBounds.center.y,farBounds.min.z);
        Assert.AreEqual(0,match.ServerFracture(CityImpactKind.Slam,contact,Vector3.forward,10,fighters));
        Assert.IsTrue(far.enabled);
        Assert.AreEqual(1,match.ServerFracture(CityImpactKind.Slam,contact,Vector3.forward,30,fighters));
        Assert.AreEqual(1,chunks.Count,"Medium impact should break one large piece from the impacted section");
        var remaining=chunks.First();
        var resting=remaining.Value;
        resting.velocity=Vector3.zero;
        resting.startedAt=match.NetworkTime-(CityFractureRules.SupportsFighter(resting.size) ? CityFractureRules.ResidueSeconds-.65 : 12.35);
        chunks[remaining.Key]=resting;
        yield return new WaitForFixedUpdate();
        var fading=city.transform.Find("Stasis debris pool/Debris "+remaining.Key);
        Assert.Less(fading.localScale.magnitude,resting.size.magnitude);
        yield return Until(()=>chunks.Count==0,"Old rubble never left the pool",2);
        Assert.IsFalse(fading.gameObject.activeSelf);
        foreach(var target in targets) Object.Destroy(target.gameObject);
        Object.Destroy(deck);
    }

    public static IEnumerator ParryBreaksStructuresRadially()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.RepelThrow,AbilityId.AttractThrow,AbilityId.Charge});
        var (kit,enemy,rival) = ArrangeFighters(25);
        yield return new WaitForSeconds(2.2f);
        var city = CityFractureWorld.InScene(rider.gameObject.scene);
        Vector3 origin = rider.transform.position;
        Vector3 away = Vector3.forward;
        var prefab = Resources.Load<GameObject>("ModularCity/WallPanel");
        var panel = Object.Instantiate(prefab, origin - away * 2f, Quaternion.identity);
        panel.transform.localScale = new Vector3(4f, 4f, .4f);
        panel.layer = 3;
        var wall = panel.GetComponent<BoxCollider>();
        city.RegisterPanel(0, wall, panel.GetComponent<Renderer>());
        // Stop the cast on solid geometry so the rear panel is exposed to the
        // actual orb pulse. An open-air throw travels beyond the panel's range.
        var stop = Object.Instantiate(prefab, origin + away * 4f, Quaternion.identity);
        stop.transform.localScale = new Vector3(4f, 6f, .4f);
        stop.layer = 3;
        Physics.SyncTransforms();
        var director = BoundaryMatchController.Instance;
        var chunks = (SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController).GetField("CityChunks",PrivateInstance).GetValue(director);
        // Two existing loose chunks on opposite sides exercise the full radial impulse.
        for (int i=0;i<2;i++)
            chunks[i]=new CityChunkState {origin=origin + (i==0 ? Vector3.left : Vector3.right)*3f,
                rotation=Quaternion.identity,size=Vector3.one,startedAt=director.NetworkTime,
                seed=41+i,motion=CityChunkMotion.Stasis};
        yield return new WaitForFixedUpdate();
        Server(kit,"ServerActivateAbility",AbilityId.RepelThrow,rider.transform.position,away);
        Assert.IsTrue(wall.enabled,"Throwing the parry orb fractured the wall");
        yield return new WaitForSeconds(.2f);
        Assert.IsTrue(wall.enabled);
        yield return Until(()=>!wall.enabled,"Parry pulse never fractured the target",2);
        Assert.IsFalse(wall.enabled,"Parry should break a structural surface behind the cast direction");
        for (int i=0;i<2;i++)
        {
            Assert.AreEqual(CityChunkMotion.Barrage,chunks[i].motion);
            Assert.Greater(Vector3.Dot(chunks[i].velocity,i==0 ? Vector3.left : Vector3.right),0f);
        }

        var bank=ColiseumAudio.Bank;
        var sources=city.GetComponentsInChildren<AudioSource>();
        AudioSource Playing(AudioClip clip) => sources.FirstOrDefault(s => s.isPlaying && s.clip==clip);
        Assert.NotNull(Playing(bank.structureShatter),"Structure break should sound at fracture time");
        Assert.NotNull(Playing(bank.debrisScatter),"Parry should scatter rubble audibly");

        var slabTarget=GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            var start=origin+Vector3.up*100f;
            slabTarget.layer=3;
            slabTarget.transform.position=start+Vector3.right*5f;
            slabTarget.transform.localScale=new Vector3(1,6,6);
            Physics.SyncTransforms();
            void Throw(float speed,CityChunkMotion motion) =>
                chunks[0]=new CityChunkState {origin=start,velocity=Vector3.right*speed,
                    rotation=Quaternion.identity,size=Vector3.one,startedAt=director.NetworkTime,
                    seed=123,motion=motion};
            chunks.Clear();
            foreach (var source in sources) source.Stop();
            yield return new WaitForSeconds(.2f);
            Throw(60,CityChunkMotion.Barrage);
            yield return Until(()=>chunks[0].motion==CityChunkMotion.Stasis && Playing(bank.debrisImpact)!=null,
                "Fast slab hit did not play the heavy smash",2);
            Assert.AreEqual(CityChunkMotion.Stasis,chunks[0].motion);
            // Isolate the medium contact from the earlier repulsion and the launch burst.
            foreach (var source in sources) source.Stop();
            yield return new WaitForSeconds(0.2f);
            slabTarget.transform.position=start+Vector3.right*3.2f;
            Physics.SyncTransforms();
            Throw(12,CityChunkMotion.Stasis);
            foreach (var source in sources) source.Stop();
            yield return Until(()=>Playing(bank.debrisScatter)!=null,"Medium-speed rubble contact did not clatter",2);
            Assert.LessOrEqual(sources.Length,4);
            foreach (var source in sources.Where(s=>s.clip))
            {
                Assert.AreEqual(1f,source.spatialBlend);
                Assert.That(source.pitch,Is.InRange(.88f,1.12f));
                Assert.That(source.volume,Is.InRange(0f,.61f));
                Assert.AreEqual(13,source.minDistance);
                Assert.AreEqual(130,source.maxDistance);
            }
        }
        finally { Object.Destroy(slabTarget); Object.Destroy(stop); Object.Destroy(panel); }
    }

    public static IEnumerator AbilityAudioVoidAndMusic()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.AccretionJet,AbilityId.Magnetar});
        var (kit,enemy,rival) = ArrangeFighters(20);
        var bank = ColiseumAudio.Bank;
        Assert.NotNull(bank);
        int Voices(AudioClip clip) => Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
            .Count(source => source.clip == clip && source.isPlaying && source.spatialBlend > 0f);

        AudioClip Cue(string name) => Resources.Load<AudioClip>("Boundary/"+name);
        var jetCharge = Cue("JetCharge");
        var poleCharge = Cue("MagnetarCharge");
        var poleActive = Cue("MagnetarActive");
        var poleBlast = Cue("MagnetarBlast");
        var jetBlast = Cue("JetBlast");
        var jetActive = Cue("JetActive");
        Assert.IsTrue(CastField(kit,AbilityId.AccretionJet,0,Vector3.down));
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,Vector3.down));
        yield return Until(()=>Voices(jetCharge)==1 && Voices(poleCharge)==1,"Missing spatial placement cue",1);
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,(Vector3.down+Vector3.right*.2f).normalized));
        yield return Until(()=>Voices(poleActive)==1,"Missing magnetic tether cue",1);
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,Vector3.forward));
        yield return Until(()=>Voices(poleBlast)==1,"Tether audio handoff failed",1);
        yield return Until(()=>Voices(jetActive)==1,"Missing jet firing cue",2);
        yield return Until(()=>Voices(jetBlast)==1 && Voices(jetCharge)==0,"Jet audio handoff failed",7);

        var music = Object.FindFirstObjectByType<EntropyMusic>().GetComponent<AudioSource>();
        music.time = music.clip.length - 0.25f;
        yield return new WaitForSecondsRealtime(0.65f);
        Assert.IsTrue(music.isPlaying && music.loop && music.time < 2f);

        var ability = kit.GetComponent<VoidAbility>();
        float Exposure(bool ownerView)
        {
            ability.BeginPresentation(kit.transform.position, 12, ownerView);
            var volume = GameObject.Find("Void Domain Presentation").GetComponent<UnityEngine.Rendering.Volume>();
            Assert.IsTrue(volume.profile.TryGet<UnityEngine.Rendering.Universal.ColorAdjustments>(out var color));
            return color.postExposure.value;
        }
        float opponentExposure = Exposure(false);
        var wave = GameObject.Find("Void Domain Presentation").transform.Find("Void Domain Expanding Horizon");
        Assert.NotNull(wave);
        Assert.Less(Vector3.Distance(wave.position, kit.transform.position + Vector3.up * .25f), .01f);
        Assert.IsFalse(wave.gameObject.activeSelf, "The dome should unfurl after the impact frame.");
        float initial = wave.localScale.x;
        yield return Until(() => wave && wave.gameObject.activeSelf && wave.localScale.x > initial,
            "Domain geometry did not expand after the impact", 1);
        ability.EndDomainPresentation();
        yield return null;
        Assert.Greater(Exposure(true),opponentExposure);
        ability.EndDomainPresentation();
    }

    public static IEnumerator VoidCutsceneReturnsTheLocalCameraAfterSkipAndTimeout()
    {
        yield return StartHost(liveCombat: true);
        var (kit, enemy, _) = ArrangeFighters(14);
        var view = rider.GetComponentInChildren<Cam>();
        var field = typeof(Cam).GetProperty("VoidShotActive", PrivateInstance);
        Assert.NotNull(field);
        bool ShotActive() => (bool)field.GetValue(view);
        void Cast(PlayerAbilities caster)
        {
            Assert.IsTrue(caster.ConfigureCpuLoadout(new[] { AbilityId.Void }));
            var charge = (SyncVar<float>)typeof(PlayerAbilities).GetField("cityDomainCharge", PrivateInstance)
                .GetValue(caster);
            charge.value = CityCombatKit.DomainCapacity;
            Server(caster, "ServerVoid", caster.transform.forward, 0);
            Assert.IsTrue(caster.CityDomainActive, "The local host rejected the equipped Void cast.");
        }

        const string motionKey = SettingsMenu.ScreenShakePreferenceKey;
        bool hadMotionPreference = PlayerPrefs.HasKey(motionKey);
        int motionPreference = PlayerPrefs.GetInt(motionKey, 1);
        PlayerPrefs.SetInt(motionKey, 1);
        try
        {
            Cast(kit);
            yield return Until(ShotActive, "Caster did not receive the Void cutscene", 2);
            var overlay = GameObject.Find("Void cutscene");
            Assert.NotNull(overlay);
            overlay.GetComponentInChildren<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.IsFalse(ShotActive());
            Assert.IsTrue(view.GameplayCamera.enabled);
            yield return null;
            kit.GetComponent<VoidAbility>().EndDomainPresentation();

            var rival = enemy.GetComponent<PlayerAbilities>();
            Cast(rival);
            yield return Until(ShotActive, "Opponent's Void did not reach the local view", 2);
            yield return Until(() => !ShotActive() && !GameObject.Find("Void cutscene"),
                "The opponent's cutscene did not release the camera and input", 3);
            Assert.IsTrue(view.GameplayCamera.enabled);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            rival.GetComponent<VoidAbility>().EndDomainPresentation();
        }
        finally
        {
            if (hadMotionPreference) PlayerPrefs.SetInt(motionKey, motionPreference);
            else PlayerPrefs.DeleteKey(motionKey);
        }
    }

    public static IEnumerator JetMovesFreeStarInsideExpandedColumn()
    {
        yield return StartHost(liveCombat: true, tactical: new[] { AbilityId.AccretionJet });
        var (kit, _, _) = ArrangeFighters(16);
        var director = BoundaryMatchController.Instance;
        yield return Until(() => director.Stars.active && !director.Stars.energized, "Star objective was inactive", 4f);
        Assert.IsTrue(CastField(kit, AbilityId.AccretionJet, 0, Vector3.down));
        var field = Fields(kit)[7];
        Assert.IsTrue(field.first.TryResolve(kit.transform, null, out var center));

        var roundField = typeof(BoundaryMatchController).GetField("round", PrivateInstance);
        var velocityField = typeof(BoundaryMatchController).GetField("ballVelocity", PrivateInstance);
        var round = director.Stars;
        round.carrier = 0;
        round.ball = center + new Vector3(9f, 25f, 0f);
        roundField.SetValue(director, round);
        velocityField.SetValue(director, Vector3.zero);

        Server(kit, "StepField", 7, field, field.started + 1.99, null);
        Assert.IsTrue(Fields(kit).ContainsKey(7));
        Server(kit, "StepField", 7, field, field.started + 2, null);

        Assert.That(((Vector3)velocityField.GetValue(director)).y, Is.LessThan(-0.5f),
            "Jet must push the free star down near the outer edge of its column");
        Assert.IsFalse(Fields(kit).ContainsKey(7));
    }

    public static IEnumerator JetPiercesOverheadFloor()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.AccretionJet,AbilityId.Charge});
        var (kit,enemy,rival)=ArrangeFighters(16);
        var fields=Fields(kit);
        var foe=enemy.GetComponent<BoundaryPlayerState>();
        Assert.IsTrue(CastField(kit,AbilityId.AccretionJet,0,Vector3.down));
        Assert.IsFalse(CastField(kit,AbilityId.HorizonLine,1,Vector3.down));
        Assert.IsTrue(fields[7].first.TryResolve(rider.transform,enemy.transform,out var center));
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            var city=CityFractureWorld.InScene(rider.gameObject.scene);
            floor.name="Intervening occupied floor";
            floor.layer=3;
            floor.transform.position=center+Vector3.up*9;
            floor.transform.localScale=new Vector3(12,0.4f,12);
            Physics.SyncTransforms();
            city.RegisterPanel(0,floor.GetComponent<BoxCollider>(),floor.GetComponent<Renderer>());
            var upper = Object.Instantiate(floor, center + Vector3.up * 17, Quaternion.identity);
            upper.transform.SetParent(floor.transform, true);
            city.RegisterPanel(0, upper.GetComponent<BoxCollider>(), upper.GetComponent<Renderer>());
            Place(enemy,center+Vector3.up*9.23f);
            float hp=foe.CurrentHealth;
            yield return null;
            var jet=rider.transform.Find("AccretionJet");
            Assert.NotNull(jet);
            var hum=jet.GetComponentInChildren<AudioSource>();
            Assert.IsTrue(hum && !hum.loop && hum.clip == Resources.Load<AudioClip>("Boundary/JetCharge") && hum.spatialBlend>0f);
            var spiral=jet.Find("Pulse").GetComponent<LineRenderer>();
            Assert.Greater(spiral.GetPosition(0).y-spiral.GetPosition(spiral.positionCount-1).y,11f);
            yield return MeasureFinalWarning(kit,7,jet.Find("Field perimeter").GetComponent<LineRenderer>());
            Assert.AreEqual(hp,foe.CurrentHealth,0.01f);
            yield return Until(()=>!fields.ContainsKey(7),"Jet did not strike at 2s",2);
            yield return Until(()=>!hum,"The targeting hum persisted after the strike",1);
            Assert.Less(foe.CurrentHealth,hp,"Column must damage through the solid floor");
            Assert.IsFalse(floor.GetComponent<Collider>().enabled,"Jet failed to punch through overhead floor");
            Assert.IsFalse(upper.GetComponent<Collider>().enabled, "Jet stopped at the first storey");
            var match=BoundaryMatchController.Instance;
            var chunks=(SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController).GetField("CityChunks",PrivateInstance).GetValue(match);
            Assert.IsTrue(chunks.Values.Any(c=>c.origin.y>center.y+7 && c.velocity.y<0));
        }
        finally { Object.Destroy(floor); }
    }

    public static IEnumerator GrappleRejectsBeyondArenaEdge()
    {
        yield return StartHost();
        Place(rider, new Vector3(ColiseumTerraces.OuterRadius - 2f, 125f, 0f));
        rider.SetViewYaw(90f);
        var kit = rider.GetComponent<PlayerAbilities>();
        var camera = rider.GetComponentInChildren<Cam>(true).GameplayCamera;
        Vector3 eye = rider.transform.position + Vector3.up * PlayerMovement.ScaleDistance(1.1f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            wall.transform.position = eye + Vector3.right * 25f;
            Physics.SyncTransforms();
            Assert.IsTrue(wall.GetComponent<Collider>().Raycast(new Ray(eye, Vector3.right), out var hit, 50f));
            Vector3 originalPosition = camera.transform.position;
            Quaternion originalRotation = camera.transform.rotation;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(Vector3.right));
            var capture = typeof(PlayerAbilities).GetMethod("TryCaptureGrappleRequest", PrivateInstance,
                null, new[] { typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType(),
                    typeof(NetworkIdentity).MakeByRefType() }, null);
            object[] request = { Vector3.zero, Vector3.zero, null };
            Assert.IsFalse((bool)capture.Invoke(kit, request), $"Unexpected anchor {request[1]} from {request[0]}");
            camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
            Server(kit, "ServerGrapple", eye, hit.point, null, -1);
            Assert.IsFalse(rider.GetComponent<GrappleAbility>().IsActive);
        }
        finally { Object.Destroy(wall); }
    }

    public static IEnumerator FallingGrappleRejectsRearAnchor()
    {
        yield return StartHost();
        Place(rider, Vector3.up * 80f);
        rider.SetViewYaw(0f);
        rider.rb.linearVelocity = Vector3.down * 8f;
        yield return new WaitForFixedUpdate();
        Assert.IsFalse(rider.IsGrounded);
        var kit = rider.GetComponent<PlayerAbilities>();
        var grapple = rider.GetComponent<GrappleAbility>();
        Vector3 eye = rider.transform.position + Vector3.up * PlayerMovement.ScaleDistance(1.1f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            wall.layer = 3;
            wall.transform.localScale = Vector3.one;
            wall.transform.position = eye + new Vector3(0f, -10f, -1.5f);
            Physics.SyncTransforms();
            Vector3 offsetEye = eye - Vector3.forward * 3f;
            Vector3 aim = (wall.transform.position - offsetEye).normalized;
            Assert.IsTrue(wall.GetComponent<Collider>().Raycast(new Ray(offsetEye, aim), out var hit, 50f));
            Assert.IsTrue(GrappleAbility.IsAimWithinServerFacing(rider.CityFacing, hit.point - offsetEye));
            Server(kit, "ServerGrapple", offsetEye, hit.point, null, -1);
            Assert.IsFalse(grapple.IsActive, "A falling cast attached behind the fighter");

            wall.transform.position = eye + new Vector3(0f, -10f, 10f);
            Physics.SyncTransforms();
            aim = (wall.transform.position - eye).normalized;
            Assert.IsTrue(wall.GetComponent<Collider>().Raycast(new Ray(eye, aim), out hit, 50f));
            var camera = rider.GetComponentInChildren<Cam>(true).GameplayCamera;
            Assert.IsTrue(camera.isActiveAndEnabled);
            Vector3 previousPosition = camera.transform.position;
            Quaternion previousRotation = camera.transform.rotation;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim));
            Server(kit, "BasePress", AbilityId.Grapple);
            camera.transform.SetPositionAndRotation(previousPosition, previousRotation);
            yield return Until(() => rider.MovementSuppressed, "Forward falling grapple did not attach", 2);
        }
        finally { Object.Destroy(wall); }
    }

    public static IEnumerator FallingGrappleKeepsConfirmedAnchor()
    {
        yield return StartHost(liveCombat: true);
        Place(rider, new Vector3(0f, 5f, -12f));
        rider.SetViewYaw(0f);
        rider.rb.linearVelocity = Vector3.down * 8f;
        yield return new WaitForFixedUpdate();
        Assert.IsFalse(rider.IsGrounded);

        var match = BoundaryMatchController.Instance;
        var roundField = typeof(BoundaryMatchController).GetField("round", PrivateInstance);
        var round = match.Stars;
        round.active = true;
        round.energized = false;
        round.carrier = 0;
        round.ball = new Vector3(0f, 22f, 8f);
        round.ship = new Vector3(70f, 22f, 8f);
        roundField.SetValue(match, round);

        var kit = rider.GetComponent<PlayerAbilities>();
        var grapple = rider.GetComponent<GrappleAbility>();
        var cameraTransform = rider.GetComponentInChildren<Cam>(true).GameplayCamera.transform;
        var cameraPosition = cameraTransform.position;
        var cameraRotation = cameraTransform.rotation;
        Vector3 eye = rider.transform.position + Vector3.up * PlayerMovement.ScaleDistance(1.1f);
        var cooldown = typeof(PlayerAbilities).GetField("serverGrappleCooldownUntil", PrivateInstance);

        // An empty sky click during the fall must not create a rope, pull, or cooldown.
        cameraTransform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(0f, 1f, .08f)));
        Server(kit, "BasePress", AbilityId.Grapple);
        cameraTransform.SetPositionAndRotation(cameraPosition, cameraRotation);
        yield return new WaitForSeconds(.08f);
        Assert.IsFalse(grapple.IsActive);
        Assert.IsFalse(rider.MovementSuppressed);
        Assert.AreEqual(0f, (float)cooldown.GetValue(kit));

        // An actual objective hit uses its validated point through the presentation update.
        Vector3 objective = match.Stars.ball;
        eye = rider.transform.position + Vector3.up * PlayerMovement.ScaleDistance(1.1f);
        cameraPosition = cameraTransform.position;
        cameraRotation = cameraTransform.rotation;
        cameraTransform.SetPositionAndRotation(eye, Quaternion.LookRotation(objective - eye));
        Server(kit, "BasePress", AbilityId.Grapple);
        cameraTransform.SetPositionAndRotation(cameraPosition, cameraRotation);
        yield return Until(() => grapple.IsActive, "Visible Star Ball did not receive the grapple", 1f);
        yield return new WaitForEndOfFrame();
        Vector3 presented = (Vector3)typeof(GrappleAbility).GetField("anchor", PrivateInstance).GetValue(grapple);
        Assert.That(Vector3.Distance(presented, objective), Is.LessThan(1f),
            "The terrain attachment overwrote the objective tether endpoint.");
        Assert.IsFalse(rider.MovementSuppressed, "An objective tether should not pull the fighter into the void.");
    }

    public static IEnumerator GrappleAcrossTerraces()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Charge});
        var (kit,enemy,rival)=ArrangeFighters();
        yield return new WaitForSeconds(2.2f);
        // Begin from a physics boundary so the cable travel starts on a reproducible tick.
        yield return new WaitForFixedUpdate();
        // Find an unobstructed sightline between the authored inner and middle terraces.
        for(int angle=5;angle<360;angle+=10)
        {
            Place(rider,ColiseumGeometry.Polar(angle,109,10f));
            Vector3 eye=rider.transform.position+Vector3.up*PlayerMovement.ScaleDistance(1.1f);
            Vector3 axis=(ColiseumGeometry.Polar(angle,144f,4.95f)-eye).normalized;
            if (!Physics.Raycast(eye,axis,out var hit,45f,1<<3,QueryTriggerInteraction.Ignore) ||
                new Vector2(hit.point.x,hit.point.z).magnitude<139f || !hit.collider.name.StartsWith("Fracturable")) continue;
            rider.SetViewYaw(angle);
            Server(kit,"ServerGrapple",eye,hit.point,null,-1);
            yield return Until(()=>rider.MovementSuppressed,"Rejected cross-ring anchor",2);
            // The rope is allowed four simulation seconds; editor load can run
            // multiple physics ticks per rendered frame during a networked fixture.
            float deadline=Time.time+GrappleAbility.MaximumActiveDuration+.5f;
            while (rider.MovementSuppressed && Time.time<deadline) yield return new WaitForFixedUpdate();
            Assert.IsFalse(rider.MovementSuppressed,"Cross-ring grapple never completed");
            float radius=new Vector2(rider.rb.position.x,rider.rb.position.z).magnitude;
            Debug.Log($"Terrace grapple {angle} anchor {hit.point} radius 109 -> {radius:F2}, velocity {rider.rb.linearVelocity}");
            Assert.Greater(radius,128,"Fighter failed to cross the gap");
            Assert.Greater(rider.rb.linearVelocity.magnitude,10,"Fighter lost all carry at the terrace lip");
            Assert.LessOrEqual(rider.rb.linearVelocity.y, rider.jumpForce / rider.rb.mass + .1f,
                "Releasing the tether launched the fighter above normal jump speed");
            yield return Until(()=>new Vector2(rider.rb.position.x,rider.rb.position.z).magnitude>=136f,
                "Carry did not reach the middle terrace tread",1);
            yield return new WaitForSeconds(1f);
            Assert.LessOrEqual(Vector3.ProjectOnPlane(rider.rb.linearVelocity, Vector3.up).magnitude,
                rider.maxSpeed * rider.wallRunSpeedMultiplier + .1f, "Grapple carry persisted after release");
            yield break;
        }
        Assert.Fail("Could not see an authored middle-terrace face");
    }

    public static IEnumerator GrappleReleaseModes()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Hollow,AbilityId.BlackThrow,AbilityId.Charge});
        var (kit,enemy,rival)=ArrangeFighters(16);
        var deck=GameObject.CreatePrimitive(PrimitiveType.Cube);
        deck.name="Reflection and tether test deck";
        deck.layer=3;
        deck.tag="Wall";
        var center=rider.transform.position+Vector3.up*12f;
        deck.transform.position=center-Vector3.up*0.5f;
        deck.transform.localScale=new Vector3(75,1,75);
        Place(rider,center);
        Place(enemy,center+Vector3.forward*16);
        yield return new WaitForSeconds(2.2f);
        Vector3 eye;
        Vector3 direction;
        // Use a normal wall collider and the permanent grapple entitlement.
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            wall.layer=3;
            wall.tag="Wall";
            eye=rider.transform.position+Vector3.up*PlayerMovement.ScaleDistance(1.1f);
            direction=Vector3.ProjectOnPlane(rider.CityFacing,Vector3.up).normalized;
            wall.transform.position=eye+direction*38f;
            wall.transform.localScale=Vector3.one*2f;
            Physics.SyncTransforms();
            Assert.IsTrue(wall.GetComponent<Collider>().Raycast(new Ray(eye,direction),out var hit,50));
            float initialDistance = Vector3.Distance(rider.rb.worldCenterOfMass, hit.point);
            Server(kit,"ServerGrapple",eye,hit.point,null,-1);
            yield return Until(() => rider.MovementSuppressed, "Cable never attached", 2);
            yield return Until(() => rider.MovementSuppressed &&
                Vector3.Distance(rider.rb.worldCenterOfMass, hit.point) < initialDistance - 1f,
                "Attached grapple did not pull the fighter toward the anchor", 2);
            Vector3 releaseVelocity = rider.rb.linearVelocity;
            Assert.Greater(Vector3.Dot(releaseVelocity, direction), 3f);
            Server(kit,"BasePress",AbilityId.Grapple);
            Assert.IsFalse(rider.MovementSuppressed,"Second grapple press did not detach");
            Assert.That((rider.rb.linearVelocity-releaseVelocity).magnitude,Is.LessThan(.01f));
            Debug.Log($"Grapple release velocity {rider.rb.linearVelocity}");
            Assert.That(rider.rb.linearVelocity.magnitude,Is.GreaterThan(3f));
            Assert.IsFalse((bool)Server(kit,"ReleasePermanentGrapple"),"Jump released a rope twice");
            for(int trial=0;trial<2;trial++)
            {
                yield return new WaitForSeconds(GrappleAbility.CooldownSeconds+.1f);
                Place(rider,center);
                direction=(Vector3.ProjectOnPlane(rider.CityFacing,Vector3.up).normalized+Vector3.up*.7f).normalized;
                eye=rider.transform.position+Vector3.up*PlayerMovement.ScaleDistance(1.1f);
                wall.transform.position=eye+direction*34;
                Physics.SyncTransforms();
                Assert.IsTrue(wall.GetComponent<Collider>().Raycast(new Ray(eye,direction),out hit,50));
                Server(kit,"ServerGrapple",eye,hit.point,null,-1);
                yield return Until(()=>rider.MovementSuppressed && rider.rb.linearVelocity.magnitude>32,"Grapple chain never gained speed",2);
                Vector3 before=rider.rb.linearVelocity;
                if (trial == 0)
                {
                    Server(rider, "RequestJump");
                    yield return Until(() => !rider.MovementSuppressed, "Jump did not release the rope", 2);
                }
                else
                {
                    // Natural arrival can occur many ticks after the initial pull.
                    // Use the velocity immediately before release as the reference.
                    double deadline = Time.realtimeSinceStartupAsDouble + 2;
                    while (rider.MovementSuppressed)
                    {
                        Assert.Less(Time.realtimeSinceStartupAsDouble, deadline, "Rope never detached at arrival");
                        before = rider.rb.linearVelocity;
                        yield return new WaitForFixedUpdate();
                    }
                }
                yield return new WaitForFixedUpdate();
                Vector3 after=rider.rb.linearVelocity;
                Debug.Log($"Grapple {(trial==0 ? "jump" : "arrival")} {before} -> {after}");
                Vector3 horizontal = Vector3.ProjectOnPlane(before, Vector3.up);
                Assert.GreaterOrEqual(Vector3.Dot(after, horizontal.normalized), horizontal.magnitude * .85f,
                    trial == 0 ? "Jump release lost horizontal momentum" : "Arrival release lost horizontal momentum");
                Assert.LessOrEqual(after.y, rider.jumpForce / rider.rb.mass + .1f,
                    "Release exceeded normal jump speed");
            }
        }
        finally { Object.Destroy(wall); }
    }

    public static IEnumerator ParryReflectsOrb()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.BlackThrow,AbilityId.Charge});
        var (kit,enemy,rival)=ArrangeFighters(16);
        Assert.IsTrue(rival.ConfigureCpuLoadout(new[]{AbilityId.RepelThrow,AbilityId.Charge,AbilityId.Magnetar}));
        var self=rider.GetComponent<BoundaryPlayerState>();
        var foe=enemy.GetComponent<BoundaryPlayerState>();
        var center=rider.transform.position+Vector3.up*18;
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.layer=3;floor.tag="Wall";floor.name="Projectile test deck";
        floor.transform.position=center-Vector3.up*0.5f; floor.transform.localScale=new Vector3(80,1,80);
        Place(rider,center); Place(enemy,center+Vector3.forward*12);
        yield return new WaitForSeconds(2.2f);
        Server(kit,"ServerActivateAbility",AbilityId.BlackThrow,rider.transform.position,Vector3.forward);
        yield return new WaitForFixedUpdate();
        var shot=Object.FindFirstObjectByType<BlackHoleKill>();
        Assert.NotNull(shot);
        Server(rival,"ServerActivateAbility",AbilityId.RepelThrow,enemy.transform.position,Vector3.back);
        yield return Until(()=>shot && shot.CityCaster==foe,"The incoming Singularity did not change allegiance",0.7f);
        Assert.Less(shot.GetComponentInParent<Rigidbody>().linearVelocity.z,0);
        yield return Until(()=>!shot,"Reflected Singularity outlived five seconds",6);
    }

    private static IEnumerator MeasureFinalWarning(PlayerAbilities kit,int key,LineRenderer ring)
    {
        var state = Fields(kit)[key];
        var match = BoundaryMatchController.Instance;
        Assert.Less(ring.widthMultiplier,0.4f);
        yield return Until(()=>ring && ring.widthMultiplier>=0.4f,"Missing final warning for "+state.ability,7);
        double remaining = state.started + ColiseumCosmicAbility.Lifetime(state.ability) - match.NetworkTime;
        Assert.That(remaining,Is.InRange(0.6,1.5));
        Debug.Log($"[Mobile warning] {state.ability} remaining={remaining:F2}s width={ring.widthMultiplier:F2}");
    }

    public static IEnumerator SingularityBlocksLane()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.BlackThrow,AbilityId.Charge});
        var (kit,enemy,rival)=ArrangeFighters(10);
        Assert.IsTrue(rival.ConfigureCpuLoadout(new[]{AbilityId.Echo,AbilityId.Charge,AbilityId.Magnetar}));
        yield return new WaitForSeconds(2.2f);
        Server(kit,"ServerActivateAbility",AbilityId.BlackThrow,rider.transform.position,Vector3.forward);
        var orb=Object.FindFirstObjectByType<BlackHoleKill>();
        Assert.NotNull(orb);
        var body=orb.GetComponentInParent<Rigidbody>();
        body.position=body.transform.position=enemy.transform.position+Vector3.right*4f;
        body.linearVelocity=Vector3.forward*10f;
        Physics.SyncTransforms();
        var shell = body.GetComponentInChildren<Collider>();
        var tag = CosmicAttachment.Capture(body.position+Vector3.right,shell,rider.transform,enemy.transform);
        Assert.AreEqual(-1,tag.support,"Spawned moving ordnance must expose a network attachment");
        var arena=Object.FindFirstObjectByType<ColiseumMobility>();
        var entry=arena.transform.TransformPoint(ColiseumMobility.Entry(ColiseumDeviceKind.JumpPad,0));
        body.position=body.transform.position=entry+Vector3.up*1.8f;
        body.linearVelocity=Vector3.zero;
        body.constraints=RigidbodyConstraints.FreezeAll;
        Assert.IsTrue(tag.TryResolve(rider.transform,enemy.transform,out var tagged));
        Assert.Less(Vector3.Distance(tagged,body.position+Vector3.right),0.15f);
        Place(enemy,entry);
        var serial=enemy.ColiseumRideSerial;
        var match=BoundaryMatchController.Instance;
        var chunks=(SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController).GetField("CityChunks",PrivateInstance).GetValue(match);
        chunks[0]=new CityChunkState{origin=body.position,rotation=Quaternion.identity,size=Vector3.one,
            startedAt=match.NetworkTime,seed=12345,motion=CityChunkMotion.Stasis};
        yield return new WaitForSeconds(0.5f);
        Assert.IsFalse(chunks.ContainsKey(0),"Singularity must consume a registered movable platform");
        Assert.AreEqual(serial,enemy.ColiseumRideSerial,"Occupied pad must reject entry");
        Server(orb,"EndFlight");
        yield return Until(()=>enemy.ColiseumRideSerial!=serial,"Pad did not reopen after the orb despawned",2);
        Assert.IsFalse(tag.TryResolve(rider.transform,enemy.transform,out _),"Despawning the tagged object must release the pole");
    }

    public static IEnumerator SwordContestAndCrescent()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Echo,AbilityId.Charge,AbilityId.Hollow});
        var (kit,enemy,rival)=ArrangeFighters(5f);
        var center=rider.transform.position+Vector3.up*18;
        var deck=GameObject.CreatePrimitive(PrimitiveType.Cube);
        deck.layer=3; deck.tag="Wall";
        deck.transform.position=center-Vector3.up*0.5f; deck.transform.localScale=new Vector3(70,1,70);
        Place(rider,center); Place(enemy,center+Vector3.forward*5f);
        var self=rider.GetComponent<BoundaryPlayerState>();var foe=enemy.GetComponent<BoundaryPlayerState>();
        var match=BoundaryMatchController.Instance;
        yield return new WaitForSeconds(2.2f);
        float hp=foe.CurrentHealth;
        Vector3 direction=(enemy.transform.position-rider.transform.position).normalized;
        Server(kit,"ServerSlice",direction,-1);
        Server(rival,"ServerSlice",-direction,-1);
        Assert.Greater((float)typeof(PlayerAbilities).GetField("clashFollowupUntil",PrivateInstance).GetValue(kit),Time.time,"Sword contest did not arm");
        Assert.AreEqual(hp,foe.CurrentHealth,"A mutual sword clash should cancel both slashes");
        // A charged projectile hitting the backstop must deal damage within the clash window.
        var backstop=GameObject.CreatePrimitive(PrimitiveType.Cube);
        backstop.layer=3;
        backstop.transform.SetPositionAndRotation(enemy.rb.position+direction*2.5f,Quaternion.LookRotation(direction));
        backstop.transform.localScale=new Vector3(8,8,.4f);
        Physics.SyncTransforms();
        int awards=match.PlaytestClashAwards;
        Server(kit,"ServerCharge",rider.transform.position,direction,1);
        yield return Until(()=>match.PlaytestClashAwards>awards,"Confirmed follow-up did not win the sword clash",1f);
        Assert.Less(foe.CurrentHealth,hp,"Clash credit requires a damaging follow-up");
        Object.Destroy(backstop);
        yield return new WaitForSeconds(1.1f);
        Place(rider,center); Place(enemy,center+Vector3.forward*13f);
        yield return new WaitForSeconds(0.15f);
        direction=(enemy.transform.position-rider.transform.position).normalized;
        Server(kit,"BasePress",AbilityId.Slice);
        yield return Until(()=>(bool)typeof(PlayerAbilities).GetField("serverSliceHoldActive",PrivateInstance).GetValue(kit),"Owner hold was not accepted",1);
        yield return new WaitForSeconds(CityCombatKit.WaveHold+0.05f);
        hp=foe.CurrentHealth;
        Server(kit,"ServerSlice",direction,-1);
        yield return Until(()=>foe.CurrentHealth<hp,"Held Slice failed beyond melee range",1);
        Assert.That(hp-foe.CurrentHealth,Is.EqualTo(SliceAbility.Damage*1.4f).Within(0.1f));
    }

    public static IEnumerator FlareConsumesDebrisAndGlassFloorClears()
    {
        yield return StartHost(liveCombat: true, tactical: new[] { AbilityId.Hollow });
        var capture = typeof(ColiseumMobility).GetMethod("TryCapture", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (int index in new[] { 0, 1, 2, 3 })
        {
            var feet = ColiseumMobility.Entry(ColiseumDeviceKind.Updraft, index);
            Assert.AreEqual(index == 1 || index == 3, capture.Invoke(null, new object[] { feet, null, 0 }));
        }
        var (kit, _, _) = ArrangeFighters();
        var match = BoundaryMatchController.Instance;
        var city = CityFractureWorld.InScene(rider.gameObject.scene);
        var source = rider.GetComponent<BoundaryPlayerState>();
        var pieces = (SyncDictionary<int, CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks", PrivateInstance).GetValue(match);
        Vector3 origin = rider.transform.position + Vector3.up * 25f;
        var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            slab.transform.position = origin + Vector3.forward * 12f;
            slab.layer = 3;
            slab.transform.localScale = new Vector3(6f, .15f, 6f);
            var box = slab.GetComponent<BoxCollider>();
            Physics.SyncTransforms();
            Server(city, "RegisterSurface", 0, box, slab.GetComponent<Renderer>(),
                new Bounds(box.center, box.size), (int)ColiseumFinish.Glass, null);
            int before = pieces.Count;
            Assert.Greater(match.ServerFracture(CityImpactKind.Slam, slab.transform.position + Vector3.up * box.bounds.extents.y, Vector3.down, 120, source, 0), 0);
            Assert.IsFalse(box.enabled);
            Assert.AreEqual(before, pieces.Count, "Broken floor glass cannot leave a pooled platform");
            var sound = Resources.Load<AudioClip>("Boundary/GlassBreak");
            Assert.IsTrue(sound && city.GetComponentsInChildren<AudioSource>().Any(a => a.clip == sound && a.isPlaying));
            var props = new MaterialPropertyBlock();
            Assert.IsTrue(city.GetComponentsInChildren<MeshRenderer>().Any(r =>
            {
                if (r.name != "City shard burst" || !r.enabled) return false;
                r.GetPropertyBlock(props);
                return props.GetFloat("_GlassShards") == 1f;
            }), "Glass should emit visible shards");
            for (int i = 0; i < 2; i++)
                pieces[i] = new CityChunkState { origin = origin + Vector3.forward * 8f + Vector3.right * i * 12f,
                    rotation = Quaternion.identity, size = Vector3.one, startedAt = match.NetworkTime, seed = i };
            yield return new WaitForFixedUpdate();
            Server(kit, "DamageStarFlare", origin, Vector3.forward, .02f, source);
            Assert.IsFalse(pieces.ContainsKey(0), "The active beam should vaporize touching debris");
            Assert.IsTrue(pieces.ContainsKey(1), "Debris outside the beam should survive");
        }
        finally { Object.Destroy(slab); }
    }

    public static IEnumerator GlassOrbitAndBeamCarving()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.AttractThrow,AbilityId.Hollow,AbilityId.BlackThrow});
        var (kit,enemy,rival)=ArrangeFighters();
        var director=BoundaryMatchController.Instance;
        yield return new WaitForSeconds(2.2f);
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var caster=rider.GetComponent<BoundaryPlayerState>();
        BoxCollider pane=null;
        foreach(var box in city.GetComponentsInChildren<BoxCollider>())
            if (box.name=="Atrium glass cell" && box.enabled) { pane=box; break; }
        Assert.NotNull(pane);
        Vector3 axis=pane.transform.TransformDirection(pane.transform.localScale.x < pane.transform.localScale.z ? Vector3.right : Vector3.forward);
        var site=pane.bounds.center-axis*2.3f;
        Place(rider,site-Vector3.up*PlayerMovement.StandingCenterHeight);
        Server(kit,"ServerActivateAbility",AbilityId.AttractThrow,rider.transform.position,axis);
        var shards=(SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController).GetField("CityChunks",PrivateInstance).GetValue(director);
        Assert.IsTrue(pane.enabled);
        yield return new WaitForSeconds(.2f);
        Assert.IsTrue(pane.enabled,"Gravity Well fractured glass in flight");
        yield return Until(()=>!pane.enabled,"Gravity pulse did not break glass",2);
        int shield=0;
        foreach(var entry in shards) if (entry.Value.motion==CityChunkMotion.Shield) shield++;
        Assert.That(shield,Is.InRange(1,4),"Gravity Well must take real glass into orbit");
        // The pulse must leave capacity for the largest supported modular fracture.
        Assert.LessOrEqual(shards.Count, 20, "Gravity Well exhausted the direct-impact debris reserve");
        Assert.IsTrue((bool)Server(city,"ReleaseOrbit",caster,axis));
        int launched=0;
        foreach(var entry in shards) if(entry.Value.motion==CityChunkMotion.Barrage) launched++;
        Assert.AreEqual(shield,launched);
        pane = null;
        Vector3 approach = default;
        foreach (var glass in city.GetComponentsInChildren<BoxCollider>())
        {
            if (glass.name != "Atrium glass cell" || !glass.enabled) continue;
            Vector3 normal = glass.transform.TransformDirection(glass.transform.localScale.x < glass.transform.localScale.z
                ? Vector3.right : Vector3.forward);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 candidate = glass.bounds.center + normal * (side * 9f);
                Vector3 aim = (glass.bounds.center - candidate).normalized;
                if (!Physics.Raycast(candidate, aim, out var first, 12f, 1 << 3, QueryTriggerInteraction.Ignore) ||
                    first.collider != glass) continue;
                pane = glass;
                approach = candidate;
                break;
            }
            if (pane) break;
        }
        Assert.NotNull(pane, "No exposed authored glass panel for the Star Flare shot");

        var constraints = enemy.rb.constraints;
        try
        {
            Assert.IsTrue(rival.ConfigureCpuLoadout(new[] { AbilityId.Hollow }));
            float eyeHeight = PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
            enemy.rb.position = enemy.transform.position = approach - Vector3.up * eyeHeight;
            enemy.rb.linearVelocity = Vector3.zero;
            enemy.rb.constraints = RigidbodyConstraints.FreezeAll;
            Physics.SyncTransforms();
            Vector3 aim = (pane.bounds.center - approach).normalized;
            Vector3 muzzle = HollowAbility.GetBlastOrigin(enemy.transform.position, aim);
            Assert.IsTrue(Physics.Raycast(muzzle, aim, out var first, 12f, 1 << 3, QueryTriggerInteraction.Ignore));
            Assert.AreSame(pane, first.collider);
            Server(rival, "ServerHollow", approach, aim, 0);
            Assert.NotNull(typeof(PlayerAbilities).GetField("serverHollowRoutine", PrivateInstance).GetValue(rival));
            var blastOrigin = typeof(PlayerAbilities).GetField("serverHollowBlastOrigin", PrivateInstance);
            yield return Until(() => (Vector3)blastOrigin.GetValue(rival) != Vector3.zero, "Star Flare windup did not fire", 3);
            Assert.Less(Vector3.Distance(muzzle, (Vector3)blastOrigin.GetValue(rival)), .1f, "Star Flare muzzle shifted during windup");
            if (pane.enabled)
            {
                var support = new object[] { pane, 0, 0 };
                bool indexed = (bool)Server(city, "TrySupport", support);
                int panelIndex = indexed ? (int)support[1] - 6 - CityFractureRules.ChunkCap : -1;
                var states = (SyncDictionary<int, CityPanelState>)typeof(BoundaryMatchController)
                    .GetField("CityPanels", PrivateInstance).GetValue(director);
                states.TryGetValue(panelIndex, out var targetState);
                var actualDirection = (Vector3)typeof(PlayerAbilities).GetField("serverHollowDirection", PrivateInstance).GetValue(rival);
                bool direct = Physics.Raycast((Vector3)blastOrigin.GetValue(rival), actualDirection, out var hit, 70, 1 << 3,
                    QueryTriggerInteraction.Ignore) && hit.collider == pane;
                var tile = pane.GetComponent<ModularCityTile>();
                System.IO.Directory.CreateDirectory(EvidenceDir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(EvidenceDir, "flare-retry-contact-metrics.txt"),
                    $"active_chunks={shards.Count} direct={direct} strain={targetState.strain:F3} fragments={(tile ? tile.fragments.Length : 0)}");
            }
            Assert.IsFalse(pane.enabled, "Star Flare reached the exposed glass lane without opening its first panel");
        }
        finally { enemy.rb.constraints = constraints; }
    }

    public static IEnumerator GravityWellBendsAnAirborneStarBall()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.AttractThrow});
        var (kit, enemy, _) = ArrangeFighters(36f);
        var director = BoundaryMatchController.Instance;
        var victim = enemy.GetComponent<BoundaryPlayerState>();
        yield return Until(() => !victim.IsServerInvulnerable, "Wait for the combat spawn shield", 3f);
        var roundField = typeof(BoundaryMatchController).GetField("round", PrivateInstance);
        var velocityField = typeof(BoundaryMatchController).GetField("ballVelocity", PrivateInstance);
        var fields = (SyncDictionary<int, CosmicFieldState>)typeof(PlayerAbilities)
            .GetField("cosmicFields", PrivateInstance).GetValue(kit);
        var chunks = (SyncDictionary<int, CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks", PrivateInstance).GetValue(director);
        var camera = rider.GetComponentInChildren<Camera>();
        camera.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        Server(kit, "PressGravityWell", 0);
        Assert.IsFalse(fields.ContainsKey(8), "First press must leave the orb undeployed");
        Server(kit, "ReleaseGravityWell", 0);
        Assert.IsTrue(fields.TryGetValue(8, out var well), "First release must deploy the orb");
        Assert.That(Vector3.Distance(well.first.point, well.second.point), Is.GreaterThan(1f),
            "Orb must travel before anchoring");
        Assert.That(director.NetworkTime - well.started, Is.InRange(0d, .12d),
            "The hold clock starts on the deployment release");

        Vector3 anchor = well.first.point;
        int looseSlot = 10;
        Vector3 loosePosition = anchor + Vector3.right * 5f;
        chunks[looseSlot] = new CityChunkState
        {
            motion = CityChunkMotion.Stasis, startedAt = director.NetworkTime - 11.9,
            origin = loosePosition, rotation = Quaternion.identity, size = Vector3.one * .65f, seed = 31
        };
        var prop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        prop.transform.position = anchor + Vector3.left * 4f;
        var body = prop.AddComponent<Rigidbody>();
        body.useGravity = false;
        Physics.SyncTransforms();

        var round = director.Stars;
        round.ball = anchor + new Vector3(-6f, 3f, 0);
        round.carrier = 0;
        round.bubble = false;
        roundField.SetValue(director, round);
        velocityField.SetValue(director, Vector3.forward * 3f);
        yield return Until(() => chunks.TryGetValue(looseSlot, out var chunk) && chunk.motion == CityChunkMotion.Shield &&
            body.isKinematic && ((Vector3)velocityField.GetValue(director)).x > 1f,
            "An anchored well must capture both loose debris and a prop and nudge the airborne Star Ball", 2f);
        Assert.Greater(((Vector3)velocityField.GetValue(director)).z, 1f, "Pull should preserve tangential momentum");
        Assert.AreEqual(0, director.Stars.carrier);

        // Supply the aim stream directly so the fixture can simulate changing the crosshair
        // while the real first-person camera continues its normal LateUpdate.
        typeof(PlayerAbilities).GetField("nextLocalWellAim", PrivateInstance).SetValue(kit, double.PositiveInfinity);
        Vector3 initialTarget = anchor + Vector3.right * 30f;
        Assert.IsTrue((bool)Server(kit, "ServerGravityWell", 0, initialTarget, true));
        well = fields[8];
        Assert.IsTrue(well.paired);
        double chargeStarted = well.launchTime;
        float before = victim.CurrentHealth;
        yield return Until(() => director.NetworkTime - chargeStarted >= .55, "Charge clock did not advance", 2f);
        Assert.IsFalse(fields[8].launched, "A second press cannot launch before one second");
        Assert.IsTrue(chunks.TryGetValue(looseSlot, out var held) && held.motion == CityChunkMotion.Shield,
            "The captured chunk must survive its original pool-return deadline during charge");
        var enemyCollider = enemy.GetComponent<CapsuleCollider>();
        Vector3 target = enemyCollider.bounds.center;
        Assert.IsTrue((bool)Server(kit, "ServerGravityWell", ~0, target, true));
        yield return Until(() => fields.TryGetValue(8, out var active) && active.launched,
            "Charge completion must launch a volley", 2f);
        Assert.That(director.NetworkTime - chargeStarted, Is.InRange(1d, 1.16d));
        well = fields[8];
        Assert.That(Vector3.Dot(well.velocity, (target - anchor).normalized), Is.GreaterThan(.99f));
        Assert.AreEqual(4, chunks.Count(entry => entry.Value.motion == CityChunkMotion.Barrage &&
            entry.Value.aim == Vector3.zero), "Pooled kinetic shards must fill the volley to four");
        yield return Until(() => victim.CurrentHealth < before, "The swept barrage should hit the enemy", 1.5f);
        yield return Until(() => !fields.ContainsKey(8), "The volley and orb must expire", 2f);
        float hold = Mathf.Clamp01((float)(chargeStarted - well.started) / 5f);
        float expected = Mathf.Lerp(12f, 36f, (Mathf.Exp(3.25f * hold) - 1f) / (Mathf.Exp(3.25f) - 1f));
        Assert.That(before - victim.CurrentHealth, Is.EqualTo(expected).Within(.02f),
            "Multiple chunks in a volley must award a single duration-based hit");
        Assert.IsFalse(chunks.ContainsKey(looseSlot));
        Assert.IsFalse(body.isKinematic);
        Object.Destroy(prop);
    }

    public static IEnumerator DomainThresholdAndKnockIn()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Void,AbilityId.Hollow,AbilityId.AttractThrow});
        var (kit,enemy,rival)=ArrangeFighters();
        var match=BoundaryMatchController.Instance;
        var first=rider.GetComponent<BoundaryPlayerState>();
        var second=enemy.GetComponent<BoundaryPlayerState>();
        GameManager.I.ReportLocalPlayerLost("test client loss declaration");
        Assert.AreEqual(GameManager.GameState.Playing,GameManager.I.State,"A client loss declaration must not finish territory play");
        yield return new WaitForSeconds(2.2f);
        Assert.IsTrue(enemy.IsStableGrounded, "Void reentry fixture must establish a safe footing");

        Server(second,"RecordOverthrowDisplacement",first,Vector3.down*20f);
        enemy.rb.position=enemy.transform.position=new Vector3(0,BoundarySkyline.HorizonY-2,0);
        Physics.SyncTransforms();
        yield return Until(()=>second.Respawning && second.VoidRespawn,"Void fall did not enter rematerialization",2);
        Vector3 landing = (Vector3)typeof(BoundaryPlayerState).GetProperty("RespawnSite",PrivateInstance).GetValue(second);
        Assert.IsTrue(Physics.Raycast(landing, Vector3.down, out var deck, 4f, 1 << 3));
        Assert.NotNull(deck.transform.GetComponentInParent<VoidFlagshipController>());
        yield return Until(()=>!second.Respawning && enemy.IsStableGrounded,"No solid landing after rematerialization",5);
        Assert.That(Vector3.Distance(enemy.TransitPhysicsFeet,deck.point),Is.LessThan(4f),
            "Void reentry should land on the reserved flagship deck");
        Assert.AreEqual(second.MaximumHealth,second.CurrentHealth);
        Assert.AreEqual(0,match.Stars.cyanScore+match.Stars.orangeScore);
        Assert.AreEqual(GameManager.GameState.Playing,GameManager.I.State);
    }
}
#endif
