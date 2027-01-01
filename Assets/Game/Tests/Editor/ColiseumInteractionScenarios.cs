#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PurrNet;
using UnityEngine;
using UnityEngine.InputSystem;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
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

    private static IEnumerator ExpectDamage(string ability, float amount)
    {
        string number = amount.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        bool Visible()
        {
            foreach (var marker in Object.FindObjectsByType<AbilityHitFeedback>(FindObjectsSortMode.None))
            {
                if (marker.name != "Ability Hit Dealt" || marker.GetComponent<CanvasGroup>().alpha < .1f) continue;
                var labels = marker.GetComponentsInChildren<UnityEngine.UI.Text>();
                if (labels.Any(t => t.text == ability) && labels.Any(t => t.text == number)) return true;
            }
            return false;
        }
        yield return Until(Visible, $"Missing visible {ability} damage of {number}", 1f);
    }

    public static IEnumerator ConfirmedDamageNumbers()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Charge,AbilityId.Hollow});
        var (kit, enemy, _) = ArrangeFighters(22);
        var self = rider.GetComponent<BoundaryPlayerState>();
        var foe = enemy.GetComponent<BoundaryPlayerState>();
        yield return new WaitForSeconds(2.2f);
        enemy.rb.constraints = RigidbodyConstraints.FreezeAll;
        float hp = foe.CurrentHealth;
        Vector3 center = enemy.transform.position + Vector3.up * PlayerMovement.ScaleDistance(ChargeAbility.TargetCenterHeight);
        kit.StartCoroutine((IEnumerator)Server(kit, "ServerRunCharge", 71, center, Vector3.forward));
        yield return Until(() => foe.CurrentHealth < hp, "Charge did not detonate", 4f);
        yield return ExpectDamage("CHARGE", ChargeAbility.FirstTickDamage);
        yield return Until(() => foe.CurrentHealth < hp - ChargeAbility.FirstTickDamage, "Missing delayed blast", 4f);
        yield return ExpectDamage("CHARGE", ChargeAbility.SecondTickDamage);
        Assert.AreEqual(hp - 24f, foe.CurrentHealth, .01f);
        Assert.AreEqual("14", GameObject.Find("Opponent Damage Number").GetComponentInChildren<UnityEngine.UI.Text>().text);

        Vector3 origin = rider.transform.position + Vector3.up * PlayerMovement.ScaleDistance(HollowAbility.TargetCenterHeight);
        Vector3 aim = (enemy.transform.position - rider.transform.position).normalized;
        Server(kit, "DamageStarFlare", origin, aim, .01f, self);
        yield return ExpectDamage("STAR FLARE", .4f);
        yield return ExpectDamage("CHARGE", ChargeAbility.SecondTickDamage);
        for (int i = 0; i < 5; i++)
            Server(kit, "DamageStarFlare", origin, aim, .02f, self);
        yield return ExpectDamage("STAR FLARE", 4.4f);
        Assert.AreEqual(hp - 28.4f, foe.CurrentHealth, .01f);

        yield return new WaitForSeconds(1.2f);
        foe.ServerGrantInvulnerability(.3f);
        Assert.IsFalse(foe.ServerTryApplyCityHit(self, 10f));
        yield return new WaitForSeconds(.4f);
        Assert.IsFalse(GameObject.Find("Ability Hit Dealt"), "Blocked hit awarded damage");
        float remaining = foe.CurrentHealth;
        Assert.IsTrue(foe.ServerTryApplyCityHit(self, 1000f));
        yield return ExpectDamage("IMPACT", remaining);
    }

    public static IEnumerator TeamDamageCredit()
    {
        yield return StartHost(liveCombat:true, teams:true);
        var match = BoundaryMatchController.Instance;
        var self = rider.GetComponent<BoundaryPlayerState>();
        var players = Object.FindObjectsByType<BoundaryPlayerState>(FindObjectsSortMode.None);
        var ally = players.Single(player => match.RingSeat(player) == 2);
        var enemy = players.Single(player => match.RingSeat(player) == -1);
        var other = players.Single(player => match.RingSeat(player) == -2);
        yield return Until(() => match.PhaseElapsed > 2.25f, "Spawn protection did not expire", 6);
        Assert.IsFalse(ally.ServerTryApplyCityHit(self, 9));
        Assert.IsTrue(enemy.ServerTryApplyCityHit(ally, 13));
        Assert.IsTrue(other.ServerTryApplyCityHit(null, 4));
        yield return new WaitForSeconds(.2f);
        Assert.IsFalse(GameObject.Find("Ability Hit Dealt"), "Credited a teammate or hazard");
        Assert.IsFalse(GameObject.Find("Opponent Damage Number"), "Leaked another player's damage");

        // Both orbs are applied in one health tick. Only one third belongs to this player.
        float before = enemy.CurrentHealth;
        enemy.ServerRegisterBlackHoleContact(1, 1, self);
        enemy.ServerRegisterBlackHoleContact(2, 2, ally);
        typeof(BoundaryPlayerState).GetField("nextHealthTickAt", PrivateInstance).SetValue(enemy, Time.time);
        Server(enemy, "ServerUpdateHealth");
        Assert.AreEqual(18f, before - enemy.CurrentHealth, .01f);
        yield return ExpectDamage("SINGULARITY ORB", 6f);
        Assert.AreEqual("6", GameObject.Find("Opponent Damage Number").GetComponentInChildren<UnityEngine.UI.Text>().text);
        Assert.IsTrue(other.ServerTryApplyCityHit(self, 3));
        Assert.IsTrue(enemy.ServerTryApplyCityHit(self, 8));
        yield return ExpectDamage("IMPACT", 3f);
        yield return ExpectDamage("IMPACT", 8f);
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
        yield return ExpectDamage("SLICE", SliceAbility.Damage);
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

        Object.Destroy(stop);
        Object.Destroy(panel);
    }

    public static IEnumerator RubbleSoundsOnlyAtContact()
    {
        yield return StartHost(liveCombat:true);
        var city = CityFractureWorld.InScene(rider.gameObject.scene);
        var director = BoundaryMatchController.Instance;
        var chunks = (SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks",PrivateInstance).GetValue(director);
        var voices = city.transform.Find("Fracture audio").GetComponentsInChildren<AudioSource>();
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            floor.layer = 3;
            floor.transform.position = rider.transform.position + Vector3.up * 100f;
            floor.transform.localScale = new Vector3(10, 1, 10);
            Physics.SyncTransforms();
            var box = floor.GetComponent<BoxCollider>();
            Server(city, "RegisterSurface", 0, box, floor.GetComponent<Renderer>(),
                new Bounds(box.center, box.size), (int)ColiseumFinish.Glass, null);
            var tick = Resources.Load<AudioClip>("Boundary/GlassTick");
            chunks[0] = new CityChunkState { origin = floor.transform.position + Vector3.up * 4,
                velocity = Vector3.down * 10, rotation = Quaternion.identity, size = Vector3.one * 2,
                startedAt = director.NetworkTime, seed = 3 };
            Assert.IsFalse(voices.Any(v => v.isPlaying), "Spawning debris must be silent");
            yield return Until(() => voices.Any(v => v.clip == tick && v.isPlaying), "Missing glass contact", 2);
            Assert.AreEqual(1, voices.Count(v => v.isPlaying), "Landing doubled the impact");
            yield return Until(() => chunks[0].velocity == Vector3.zero, "Block never settled", 2);
            yield return new WaitForSeconds(.4f);
            Assert.IsFalse(voices.Any(v => v.isPlaying), "Settled rubble must be silent");
            Assert.IsEmpty(city.transform.Find("Stasis debris pool").GetComponentsInChildren<AudioSource>(true));
        }
        finally { Object.Destroy(floor); }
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
        Assert.IsFalse(music.isPlaying, "Menu music continued during gameplay.");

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
            var match = BoundaryMatchController.Instance;
            var owner = rider.GetComponent<BoundaryPlayerState>();
            var other = enemy.GetComponent<BoundaryPlayerState>();
            Place(rider, new Vector3(-4, -56, 0));
            Place(enemy, new Vector3(4, -56, 0));
            rider.rb.linearVelocity = new Vector3(2,-12,0);
            enemy.rb.linearVelocity = new Vector3(-1,-18,0);
            yield return Until(() => owner.EscapeProgress > .03f && other.EscapeProgress > .03f,
                "Both fighters must be falling before casting", 2);
            Cast(kit);
            yield return Until(ShotActive, "Caster did not receive the Void cutscene", 2);
            var overlay = GameObject.Find("Void cutscene");
            Assert.NotNull(overlay);
            overlay.GetComponentInChildren<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.IsFalse(ShotActive());
            Assert.IsTrue(view.GameplayCamera.enabled);
            yield return null;
            var a = rider.rb.position;
            var b = enemy.rb.position;
            var velocity = rider.rb.linearVelocity;
            float warning = owner.EscapeProgress;
            float otherWarning = other.EscapeProgress;
            double clock = match.NetworkTime;
            Assert.IsTrue(kit.CityCastLocked && enemy.GetComponent<PlayerAbilities>().CityCastLocked);
            yield return new WaitForSecondsRealtime(.8f);
            Assert.AreEqual(0f, Time.timeScale, "Skipping the camera released gameplay");
            Assert.AreEqual(clock, match.NetworkTime, .003);
            Assert.AreEqual(a, rider.rb.position);
            Assert.AreEqual(b, enemy.rb.position);
            Assert.AreEqual(velocity, rider.rb.linearVelocity);
            Assert.AreEqual(warning, owner.EscapeProgress, .001f);
            Assert.AreEqual(otherWarning, other.EscapeProgress, .001f);
            yield return Until(() => rider.rb.position.y < a.y - .1f && enemy.rb.position.y < b.y - .1f,
                "Both fighters should resume falling", 2);
            Assert.IsFalse(owner.Respawning || other.Respawning);
            kit.GetComponent<VoidAbility>().EndDomainPresentation();

            var rival = enemy.GetComponent<PlayerAbilities>();
            Cast(rival);
            yield return Until(ShotActive, "Opponent's Void did not reach the local view", 2);
            yield return Until(() => !ShotActive() && !GameObject.Find("Void cutscene") && Time.timeScale > 0,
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

    public static IEnumerator JetSurvivesPlatformLoss()
    {
        yield return StartHost(liveCombat:true, tactical:new[]{AbilityId.AccretionJet});
        var (kit,_,_) = ArrangeFighters(20);
        var city = CityFractureWorld.InScene(rider.gameObject.scene);
        var ground = GameObject.Find("Controlled duel floor");
        var support = ground.GetComponent<BoxCollider>();
        city.RegisterPanel(0,support,ground.GetComponent<Renderer>());
        Assert.IsTrue(CastField(kit,AbilityId.AccretionJet,0,Vector3.down));
        var fields = Fields(kit);
        var armed = fields[7];
        Assert.GreaterOrEqual(armed.first.support,6);
        Assert.IsTrue(armed.first.TryResolve(rider.transform,null,out var mark));
        Server(city,"SurgeMagnetar",mark,mark+Vector3.forward,ColiseumCosmicAbility.MagnetarHitRadius);
        Assert.IsFalse(support.enabled);
        var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            target.layer = 3;
            target.transform.position = mark + Vector3.up * 14f;
            target.transform.localScale = new Vector3(5,.5f,5);
            var panel = target.GetComponent<BoxCollider>();
            city.RegisterPanel(0,panel,target.GetComponent<Renderer>());
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(fields.ContainsKey(7), "Lost support canceled the jet");
            Assert.AreEqual(0,fields[7].first.support);
            Assert.AreEqual(mark,fields[7].first.point);
            Assert.AreEqual(armed.started,fields[7].started);
            Assert.IsTrue(panel.enabled);
            yield return Until(()=>!fields.ContainsKey(7),"Jet never fired",4);
            Assert.IsFalse(panel.enabled,"Detached jet did not strike above the original mark");
        }
        finally { Object.Destroy(target); }
    }

    public static IEnumerator JetPiercesOverheadFloor()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.AccretionJet,AbilityId.Charge});
        var (kit,enemy,rival)=ArrangeFighters(16);
        var fields=Fields(kit);
        var foe=enemy.GetComponent<BoundaryPlayerState>();
        var ground=GameObject.Find("Controlled duel floor");
        var support=ground.GetComponent<BoxCollider>();
        CityFractureWorld.InScene(rider.gameObject.scene).RegisterPanel(0,support,ground.GetComponent<Renderer>());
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
            var perimeter = jet.Find("Field perimeter").GetComponent<LineRenderer>();
            Assert.AreEqual(10f,Vector3.Distance(center,perimeter.GetPosition(0)),.01f);
            yield return MeasureFinalWarning(kit,7,perimeter);
            Assert.AreEqual(hp,foe.CurrentHealth,0.01f);
            yield return Until(()=>!fields.ContainsKey(7),"Jet did not strike at 2s",2);
            var column = GameObject.Find("Accretion plasma column").GetComponent<LineRenderer>();
            Assert.AreEqual(20f,column.startWidth,.01f);
            Assert.AreEqual(column.startWidth,column.endWidth,.01f);
            yield return Until(()=>!hum,"The targeting hum persisted after the strike",1);
            Assert.Less(foe.CurrentHealth,hp,"Column must damage through the solid floor");
            yield return ExpectDamage("ACCRETION JET", 38f);
            Assert.IsFalse(support.enabled,"Jet left the marked platform intact");
            Assert.IsFalse(floor.GetComponent<Collider>().enabled,"Jet failed to punch through overhead floor");
            Assert.IsFalse(upper.GetComponent<Collider>().enabled, "Jet stopped at the first storey");
            var match=BoundaryMatchController.Instance;
            var chunks=(SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController).GetField("CityChunks",PrivateInstance).GetValue(match);
            Assert.IsTrue(chunks.Values.Any(c=>c.origin.y>center.y+7 && c.velocity.y<0));
        }
        finally { Object.Destroy(floor); }
    }

    public static IEnumerator GrappleVoidRecoverySurfaces()
    {
        yield return StartHost(liveCombat: true);
        var kit = rider.GetComponent<PlayerAbilities>();
        RaycastHit CheckSurface(Vector3 origin, Vector3 direction, float range)
        {
            object[] ray = { origin, direction, range, null };
            Assert.IsTrue((bool)Server(kit, "GrappleRay", ray), $"No surface from {origin}");
            var hit = (RaycastHit)ray[3];
            object[] target = { hit, false, null, null };
            Assert.IsTrue((bool)Server(kit, "TryResolveGrappleTarget", target),
                $"Rejected {hit.collider.name} at {hit.point}");
            Assert.IsFalse((bool)target[1]);
            return hit;
        }

        void CheckLanding(Vector3 top)
        {
            var hit = CheckSurface(top + Vector3.up * 2f, Vector3.down, 2.1f);
            Assert.AreEqual(top.y, hit.point.y, .03f);
        }

        for (int pad = 0; pad < 4; pad++)
        {
            float angle = 45f + pad * 90f;
            CheckLanding(P(angle, 14f, -19f));
            CheckLanding(P(angle, 23f, -16.5f));
            CheckLanding(P(angle + 11.25f, 48f, -11.75f));
            for (int side = -1; side <= 1; side += 2)
            {
                CheckLanding(P(angle + side * 16f, 32f, -14.5f));
                CheckLanding(P(angle + side * 14f, 42f, -12.5f));
            }
        }

        // Fire the permanent control at the side of the first tilted tower from the low catch.
        Place(rider, P(45f, 17.5f, -19f));
        rider.SetViewYaw(45f);
        var eye = rider.transform.position + Vector3.up * PlayerMovement.ScaleDistance(1.1f);
        var aim = (P(45f, 23f, -19f) - eye).normalized;
        var wall = CheckSurface(eye, aim, GrappleAbility.ReleaseDistance);
        Assert.Less(wall.normal.y, .65f);
        var camera = rider.GetComponentInChildren<Cam>(true).GameplayCamera.transform;
        var oldPosition = camera.position;
        var oldRotation = camera.rotation;
        camera.SetPositionAndRotation(eye, Quaternion.LookRotation(aim));
        Server(kit, "BasePress", AbilityId.Grapple);
        camera.SetPositionAndRotation(oldPosition, oldRotation);
        var start = rider.rb.position;
        var radial = P(45f, 1f, 0f);
        yield return Until(() => Vector3.Dot(rider.rb.position - start, radial) > .6f,
            "A short grapple failed to pull the stationary player toward the tower", 1f);
        yield return Until(() => !rider.GetComponent<GrappleAbility>().IsActive && !rider.MovementSuppressed,
            "Short grapple did not release", 1f);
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

            Assert.AreEqual(63.75f, GrappleAbility.MaximumRange);
            Assert.AreEqual(4.6875f, grapple.CooldownDuration);
            wall.transform.position = eye + Vector3.forward * 64.5f;
            Physics.SyncTransforms();
            Server(kit, "ServerGrapple", eye, eye + Vector3.forward * 64f, null, -1);
            Assert.IsFalse(grapple.IsActive, "The server accepted a target beyond 63.75 units");
            wall.transform.position = eye + new Vector3(0f, -10f, 63f);
            Physics.SyncTransforms();
            aim = (wall.transform.position - eye).normalized;
            Assert.IsTrue(wall.GetComponent<Collider>().Raycast(new Ray(eye, aim), out hit, GrappleAbility.MaximumRange));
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
        var victim = enemy.GetComponent<BoundaryPlayerState>();
        float hp = victim.CurrentHealth;
        var serial=enemy.ColiseumRideSerial;
        var match=BoundaryMatchController.Instance;
        var chunks=(SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController).GetField("CityChunks",PrivateInstance).GetValue(match);
        chunks[0]=new CityChunkState{origin=body.position,rotation=Quaternion.identity,size=Vector3.one,
            startedAt=match.NetworkTime,seed=12345,motion=CityChunkMotion.Stasis};
        yield return new WaitForSeconds(0.5f);
        Assert.IsFalse(chunks.ContainsKey(0),"Singularity must consume a registered movable platform");
        Assert.AreEqual(serial,enemy.ColiseumRideSerial,"Occupied pad must reject entry");
        Server(orb,"EndFlight");
        Assert.Less(victim.CurrentHealth, hp);
        yield return ExpectDamage("SINGULARITY ORB", hp - victim.CurrentHealth);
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
        yield return ExpectDamage("SLICE", SliceAbility.Damage * 1.4f);
    }

    public static IEnumerator FlareBlastsDebrisAndGlassFloorClears()
    {
        yield return StartHost(liveCombat: true, tactical: new[] { AbilityId.Hollow });
        var capture = typeof(ColiseumMobility).GetMethod("TryCapture", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (int index in new[] { 0, 1, 2, 3 })
        {
            var feet = ColiseumMobility.Entry(ColiseumDeviceKind.Updraft, index);
            Assert.AreEqual(false, capture.Invoke(null, new object[] { feet, null, 0 }));
            feet = ColiseumMobility.Entry(ColiseumDeviceKind.Drift,index);
            Assert.AreEqual(false, capture.Invoke(null, new object[] { feet, null, 0 }));
            feet = ColiseumMobility.Entry(ColiseumDeviceKind.JumpPad,index);
            Assert.AreEqual(true, capture.Invoke(null, new object[] { feet, null, 0 }));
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
            Assert.IsTrue(pieces.ContainsKey(0), "Beam must not erase a chunk");
            var launched=pieces[0];
            Assert.Greater(launched.velocity.z,5f);
            Assert.AreEqual(Vector3.zero,pieces[1].velocity);
            yield return new WaitForFixedUpdate();
            Server(kit, "DamageStarFlare", origin, Vector3.forward, .02f, source);
            Assert.AreEqual(launched.startedAt,pieces[0].startedAt,"Damage ticks must not kick the same chunk repeatedly");
            Assert.AreEqual(launched.velocity,pieces[0].velocity);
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

    public static IEnumerator GravityWellShredsExposedWallsButStopsAtCover()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.AttractThrow});
        var (_,enemy,_)=ArrangeFighters(18);
        var match=BoundaryMatchController.Instance;
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var caster=rider.GetComponent<BoundaryPlayerState>();
        var victim=enemy.GetComponent<BoundaryPlayerState>();
        yield return Until(()=>!victim.IsServerInvulnerable,"Spawn immunity",4);
        var target=enemy.GetComponent<CapsuleCollider>().bounds.center;
        var origin=target-Vector3.forward*16;
        BoxCollider Wall(Vector3 point)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.layer=3;
            go.transform.position=point;
            go.transform.localScale=new Vector3(4,4,.45f);
            var box=go.GetComponent<BoxCollider>();
            city.RegisterPanel(0,box,go.GetComponent<Renderer>());
            return box;
        }
        var exposed=Wall(origin-Vector3.forward*21);
        var occluded=Wall(origin-Vector3.forward*22);
        var distant=Wall(origin-Vector3.forward*31);
        Physics.SyncTransforms();
        Server(city,"CaptureGravityWell",caster,origin,match.NetworkTime);
        Server(city,"ImplodeStructure",origin,Vector3.forward);
        Assert.IsFalse(exposed.enabled,"The anchored pulse should break an exposed wall at 21m");
        Assert.IsTrue(occluded.enabled && distant.enabled,"Only visible surfaces inside the radius may break");
        var chunks=(SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks",PrivateInstance).GetValue(match);
        Assert.IsTrue(chunks.Values.Any(c=>c.velocity.z>0 && c.origin.z<origin.z-18));
        var cover=Wall(origin+Vector3.forward*8);
        Physics.SyncTransforms();
        var before=victim.CurrentHealth;
        var field=new CosmicFieldState { first=new CosmicAttachment { point=origin }, velocity=Vector3.forward };
        Server(city,"FireGravityWell",caster,field,target,54f,match.NetworkTime);
        Assert.IsFalse(chunks.Values.Any(c=>c.motion==CityChunkMotion.Stasis && c.origin.z<origin.z-18),
            "Loose pieces in the exposed well radius must collapse on release");
        yield return Until(()=>!cover.enabled,"Volley should fracture the covering wall",1);
        yield return new WaitForSeconds(.35f);
        Assert.AreEqual(before,victim.CurrentHealth,"Later shards crossed cover broken by the same volley");
        Assert.IsFalse(chunks.Values.Any(c=>c.motion==CityChunkMotion.Barrage));
    }

    public static IEnumerator SouthCourtHasBreakableAlloyAndClearSkybridge()
    {
        yield return StartHost(liveCombat:true);
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var lookup=(System.Collections.Generic.Dictionary<Collider,int>)typeof(CityFractureWorld)
            .GetField("panelByCollider",PrivateInstance).GetValue(city);
        var panels=(IList)typeof(CityFractureWorld).GetField("panels",PrivateInstance).GetValue(city);
        if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("BOUNDARY_PLAYTEST_OUTPUT")))
        {
            yield return ContactPhoto("south-court",new Vector3(4,24,-166),new Vector3(3,21,-204));
            yield return ContactPhoto("south-floor",new Vector3(1,14.5f,-188),new Vector3(7,18,-210));
        }
        var gate=ColiseumSkybridge.OuterGate;
        var span=Vector3.ProjectOnPlane(ColiseumSkybridge.InnerGate-gate,Vector3.up).normalized;
        var outer=ColiseumSkybridge.DeckEnd(false);
        var along=(ColiseumSkybridge.DeckEnd(true)-outer).normalized;
        float apron=Vector3.Distance(gate,outer);
        for (int i=0;i<=32;i++)
        {
            var center=(i<apron ? gate+span*i : outer+along*(i-apron))+Vector3.up*1.8f;
            var hits=Physics.OverlapBox(center,new Vector3(4.95f,1.1f,.5f),
                Quaternion.LookRotation(span),1<<3,QueryTriggerInteraction.Ignore);
            Assert.IsEmpty(hits,"Blocked south span at "+center+": "+string.Join(", ",hits.Select(c=>c.name)));
        }
        Assert.IsFalse(lookup.Keys.Any(c=>c.name=="Atrium glass cell" &&
            c.bounds.center.z < -185 && Mathf.Abs(c.bounds.center.x)<19));
        for (int i=60;i<74;i++)
        {
            var point=ColiseumGeometry.Polar((i+.5f)*360/128,186,12);
            Assert.IsTrue(Physics.Raycast(point+Vector3.up*.5f,Vector3.down,out var floor,1,1<<3,
                QueryTriggerInteraction.Ignore),"Missing floor at "+point);
            var panel=panels[lookup[floor.collider]];
            Assert.AreEqual((int)ColiseumFinish.Slate,panel.GetType().GetField("palette",PrivateInstance)
                .GetValue(panel),"Expected regular alloy deck at "+point);
        }
        var origin=new Vector3(2.5f,12.5f,-203);
        Assert.IsTrue(Physics.Raycast(origin,Vector3.down,out var hit,1,1<<3,QueryTriggerInteraction.Ignore));
        var match=BoundaryMatchController.Instance;
        Assert.Greater(match.ServerFracture(CityImpactKind.Slam,hit.point,Vector3.down,120,null,0),0);
        Assert.IsFalse(hit.collider.enabled);
        Assert.IsFalse(Physics.Raycast(origin,Vector3.down,1,1<<3,QueryTriggerInteraction.Ignore),
            "A duplicate floor survived the breach");
        Server(match,"ServerResetFractures");
        Assert.IsTrue(hit.collider.enabled);
    }

    public static IEnumerator InfillTowersHaveDestructibleBodies()
    {
        yield return StartHost(liveCombat:true);
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var panels=(System.Collections.Generic.Dictionary<Collider,int>)typeof(CityFractureWorld)
            .GetField("panelByCollider",PrivateInstance).GetValue(city);
        var sites=((float angle,float radius,float y,float tilt)[])typeof(ColiseumUndercity)
            .GetField("Infill",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        Assert.AreEqual(64,sites.Length);
        foreach (var module in city.GetComponentsInChildren<ModularCityTile>())
        {
            var material=module.GetComponent<Renderer>().sharedMaterial;
            Assert.AreNotEqual("Coliseum Violet",material.name,"Purple building module at "+module.transform.position);
        }
        Assert.AreEqual(2,sites.Skip(30).Count(s=>s.radius<90 && s.tilt>=20));
        var bodies=new System.Collections.Generic.HashSet<int>();
        var panelList=(IList)typeof(CityFractureWorld).GetField("panels",PrivateInstance).GetValue(city);
        for (int i=0;i<sites.Length;i++)
        {
            var site=sites[i];
            Quaternion frame=Quaternion.Euler(0,site.angle,0)*Quaternion.Euler(-site.tilt,0,0)*
                Quaternion.Euler(0,(i*17%35)-17,0);
            Vector3 up=frame*Vector3.up;
            var foot=ColiseumGeometry.Polar(site.angle,site.radius,site.y);
            var cell=Physics.OverlapSphere(foot+up*3,.1f,1<<3,QueryTriggerInteraction.Ignore)
                .FirstOrDefault(c=>c is BoxCollider && panels.ContainsKey(c) &&
                    Quaternion.Angle(c.transform.rotation,frame)<.1f && c.name.StartsWith("Solid ") &&
                    Mathf.Abs(Vector3.Dot(c.transform.position-foot,up)-c.transform.localScale.y*.5f)<.1f);
            Assert.IsNotNull(cell,"Missing destructible tower at "+foot);
            Assert.IsTrue(bodies.Add(panels[cell]),"Two towers share the same body");
            if (site.tilt > 0) Assert.AreEqual("Void black alloy",cell.GetComponent<Renderer>().sharedMaterial.name);
            else if (i%5==3) Assert.AreEqual("Coliseum Obsidian",cell.GetComponent<Renderer>().sharedMaterial.name);
            var source=panelList[panels[cell]];
            var details=(IList)source.GetType().GetField("markings",PrivateInstance).GetValue(source);
            Assert.IsNotNull(details,"Windows must follow the tower at "+foot);
            var window=(Renderer)details[0];
            var trim=window.GetComponent<MeshCollider>();
            Assert.IsNotNull(trim);
            Assert.AreEqual(panels[cell],panels[trim],"Cladding must break with its supporting panel");
            Assert.IsTrue(window.enabled && trim.enabled);
            Server(city,"ApplyPanel",panels[cell],new CityPanelState {broken=true},false,0d);
            Assert.IsFalse(window.enabled || trim.enabled || cell.enabled,"Window and collider survived a breach");
            Server(city,"ApplyPanel",panels[cell],default(CityPanelState),false,0d);
            Assert.IsTrue(window.enabled && trim.enabled && cell.enabled,"Detail did not reset for a rematch");
        }
        Material voidAlloy = null;
        for (int pad = 0; pad < 4; pad++)
        for (int side = -1; side <= 1; side++)
        {
            var point = ColiseumGeometry.Polar(45 + 90*pad + 16*side, side == 0 ? 23 : 32, side == 0 ? -16.5f : -14.5f);
            Assert.IsTrue(Physics.Raycast(point + Vector3.up, Vector3.down, out var hit, 1.1f, Ground));
            var skin = hit.collider.GetComponent<MeshRenderer>();
            if (!voidAlloy) voidAlloy = skin.sharedMaterial;
            Assert.AreSame(voidAlloy, skin.sharedMaterial);
            Color32 tint = skin.sharedMaterial.GetColor("_BaseColor");
            Assert.IsTrue(tint.b > tint.r && tint.r > tint.g && tint.b < 45 && tint.b - tint.g < 22,
                "Keep the void towers near black with a subtle violet tint");
            Assert.Zero(skin.sharedMaterial.GetFloat("_Emission"));
            int panel = panels[hit.collider];
            Assert.IsTrue(bodies.Add(panel));
            Server(city,"ApplyPanel",panel,new CityPanelState {broken=true},false,0d);
            Assert.IsFalse(hit.collider.enabled || skin.enabled);
            Server(city,"ApplyPanel",panel,default(CityPanelState),false,0d);
            Assert.IsTrue(hit.collider.enabled && skin.enabled);
        }
    }

    public static IEnumerator BuildingCladdingMatchesHeadlessPanelIdsAndMovesWithTheCut()
    {
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        int[] previous=null;
        foreach (bool visuals in new[]{false,true})
        {
            yield return null;
            var root=new GameObject("Building fracture replay");
            try
            {
                ColiseumMap.Build(root.transform,visuals);
                var world=root.GetComponentInChildren<CityFractureWorld>();
                var owners=(System.Collections.Generic.Dictionary<Collider,int>)typeof(CityFractureWorld)
                    .GetField("panelByCollider",flags).GetValue(world);
                var panels=(System.Collections.IList)typeof(CityFractureWorld).GetField("panels",flags).GetValue(world);
                var ids=new System.Collections.Generic.List<int>{panels.Count};
                int apartment=-1;
                foreach (var pair in owners)
                {
                    if (pair.Key.name!="Tower cladding") continue;
                    ids.Add(pair.Value);
                    // The seven-by-four window sign on the original apartment.
                    var sign=new Vector3(-41,31,72)+Quaternion.Euler(0,-9f,0)*new Vector3(0,-72*.42f,-14*.435f-.5f);
                    if (pair.Key.bounds.Contains(sign)) apartment=pair.Value;
                }
                Assert.Greater(ids.Count,200);
                if (!visuals) { previous=ids.ToArray(); continue; }
                CollectionAssert.AreEqual(previous,ids);
                Assert.GreaterOrEqual(apartment,0,"Apartment display lacks a supporting panel");
                var cell=panels[apartment];
                var trim=(MeshCollider)cell.GetType().GetField("cladding",flags).GetValue(cell);
                var apply=typeof(CityFractureWorld).GetMethod("ApplyPanel",flags);
                apply.Invoke(world,new object[]{apartment,new CityPanelState{broken=true},false,4d});
                Assert.IsFalse(trim.enabled || trim.GetComponent<Renderer>().enabled);
                var replay=typeof(CityFractureWorld).GetMethod("ApplyChunk",flags);
                var state=new CityChunkState {seed=panels.Count*3+apartment,rotation=Quaternion.identity,
                    origin=Vector3.up*12,size=new Vector3(5,.7f,4),startedAt=2};
                var slot=world.transform.Find("Stasis debris pool/Debris 0");
                var cut=slot.Find("Cut facade").GetComponent<MeshFilter>();
                replay.Invoke(world,new object[]{0,state,false,4d});
                var vertices=slot.GetComponent<MeshFilter>().sharedMesh.vertices;
                Assert.IsTrue(cut.GetComponent<Renderer>().enabled);
                Assert.Greater(cut.sharedMesh.vertexCount,0);
                var skin = (Renderer)cell.GetType().GetField("skin",flags).GetValue(cell);
                Assert.AreEqual("Void black alloy", skin.sharedMaterial.name);
                Assert.AreSame(skin.sharedMaterial, slot.GetComponent<Renderer>().sharedMaterial);
                // The freshly built pool only assigns a clip when it emits an impact.
                var voices = world.transform.Find("Fracture audio").GetComponentsInChildren<AudioSource>();
                Assert.IsNotEmpty(voices);
                Assert.IsFalse(voices.Any(a => a.clip != null),
                    "Late snapshots must be silent across the fracture audio pool");
                Assert.AreSame(slot.GetComponent<MeshFilter>().sharedMesh,slot.GetComponent<MeshCollider>().sharedMesh);
                state.seed+=panels.Count;
                replay.Invoke(world,new object[]{0,state,false,4d});
                CollectionAssert.AreNotEqual(vertices,slot.GetComponent<MeshFilter>().sharedMesh.vertices);
                state.seed-=panels.Count;
                replay.Invoke(world,new object[]{0,state,false,4d});
                CollectionAssert.AreEqual(vertices,slot.GetComponent<MeshFilter>().sharedMesh.vertices);
            }
            finally { if (root) Object.Destroy(root); }
            yield return null;
        }
    }

    public static IEnumerator SeveredTowerDropsTexturedPlatforms()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Hollow});
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var match=BoundaryMatchController.Instance;
        var pieces=(SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks",PrivateInstance).GetValue(match);
        var lookup=(System.Collections.Generic.Dictionary<Collider,int>)typeof(CityFractureWorld)
            .GetField("panelByCollider",PrivateInstance).GetValue(city);
        var all=(IList)typeof(CityFractureWorld).GetField("panels",PrivateInstance).GetValue(city);
        var foot=ColiseumGeometry.Polar(32,166,-26);
        var tower=lookup.Keys.OfType<BoxCollider>().Where(box=>box.GetComponent<ModularCityTile>() &&
            Vector3.ProjectOnPlane(box.transform.position-foot,Vector3.up).magnitude<.1f)
            .OrderBy(box=>box.transform.position.y).ToArray();
        Assert.GreaterOrEqual(tower.Length,4);
        var target=tower[1];
        var top=tower.Last();
        var axis=target.transform.forward;
        Assert.Greater(match.ServerFracture(CityImpactKind.Hollow,target.transform.position-axis*7,axis,65,null,14),0);
        Assert.IsFalse(target.enabled);
        Assert.IsFalse(top.enabled,"Unsupported crown remained in the air");
        Assert.IsTrue(tower[0].enabled,"Grounded base outside the blast was lost");
        var pool=city.transform.Find("Stasis debris pool");
        Assert.IsTrue(pieces.Any(pair=>pair.Value.seed%all.Count==lookup[top] && pair.Value.velocity.y<0 &&
            !pool.GetChild(pair.Key).GetComponent<Collider>().isTrigger),"No walkable falling crown");
        var trims=pool.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled && r.name=="Cut facade").ToArray();
        Assert.IsNotEmpty(trims);
        var uv=new System.Collections.Generic.List<Vector4>();
        Assert.IsTrue(trims.Any(r=>{
            r.GetComponent<MeshFilter>().sharedMesh.GetUVs(0,uv);
            return uv.Any(v=>v.w>=4);
        }),"The source window palette was lost");
        Assert.IsTrue(pool.GetComponentsInChildren<AudioSource>().Where(a=>a.isPlaying && a.clip)
            .Select(a=>a.pitch).Distinct().Count()>1,"Expected distinct spatial rubble sounds");
        yield return new WaitForSeconds(.25f);
        Assert.IsTrue(pieces.Any(pair=>pair.Value.seed%all.Count==lookup[top] &&
            pool.GetChild(pair.Key).position.y<top.transform.position.y-.1f));
        Server(match,"ServerResetFractures");
        Assert.IsTrue(top.enabled && target.enabled);
        Assert.AreEqual(0,pieces.Count);
    }

    public static IEnumerator TouchGravityWellRelease()
    {
        var settings = InputSystem.settings;
        var priorFocus = settings.editorInputBehaviorInPlayMode;
        var priorBackground = settings.backgroundBehavior;
        var priorCursor = Cursor.lockState;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        var device = InputSystem.AddDevice<Touchscreen>();
        try
        {
            using var view = new PhoneViewport(2000, 900);
            yield return StartHost(liveCombat:true, tactical:new[]{AbilityId.AttractThrow});
            var (kit, enemy, _) = ArrangeFighters(36f);
            var match = BoundaryMatchController.Instance;
            var fields = Fields(kit);
            var camera = rider.GetComponentInChildren<Cam>();
            Cursor.lockState = CursorLockMode.None;
            typeof(Cam).GetField("pitch", PrivateInstance).SetValue(camera, -28f);
            var victim = enemy.GetComponent<BoundaryPlayerState>();
            yield return Until(() => !victim.IsServerInvulnerable, "Wait for the combat spawn shield", 3f);
            var control = ((UnityEngine.UI.Button)Server(kit, "GetAbilityButton", 0)).GetComponent<RectTransform>();
            yield return Tap(device, control);
            Assert.IsTrue(fields.TryGetValue(8, out var well) && !well.launched, "First tap must deploy the orb");
            var point = RectTransformUtility.WorldToScreenPoint(null, control.TransformPoint(control.rect.center));
            var before = camera.GameplayCamera.transform.forward;
            Finger(device, 3, point, TouchPhase.Began);
            yield return null;
            yield return null;
            Assert.IsFalse(fields[8].launched, "Second press fired before release");
            point += Vector2.left * 140f;
            Finger(device, 3, point, TouchPhase.Moved);
            yield return null;
            yield return null;
            Assert.Greater(Vector3.Angle(before, camera.GameplayCamera.transform.forward), 1f, "Dragging Well must turn the camera");
            yield return Until(() => match.NetworkTime - well.started > 10.1, "Charge clock stopped", 12f);
            Assert.IsFalse(fields[8].launched, "Well fired at the old ten-second limit");
            var target = (Vector3)Server(kit, "LocalWellAimTarget");
            Finger(device, 3, point, TouchPhase.Ended);
            yield return null;
            yield return null;
            var shot = fields[8];
            Assert.IsTrue(shot.launched, "Lifting the aiming finger must fire");
            Assert.Greater(Vector3.Dot(shot.velocity, (target - shot.first.point).normalized), .99f);
            yield return Until(() => !fields.ContainsKey(8), "Manual volley did not expire", 2.5f);

            yield return Tap(device, control);
            double started = fields[8].started;
            point = RectTransformUtility.WorldToScreenPoint(null, control.TransformPoint(control.rect.center));
            Finger(device, 4, point, TouchPhase.Began);
            yield return Until(() => fields.TryGetValue(8, out var orb) && orb.launched, "No auto-fire", 22f);
            Assert.That(fields[8].launchTime - started, Is.InRange(20d, 20.25d));
            yield return Until(() => !fields.ContainsKey(8), "Automatic volley did not expire", 2.5f);
            Finger(device, 4, point, TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.IsFalse(fields.ContainsKey(8), "Lifting after auto-fire must not deploy another orb");
        }
        finally
        {
            InputSystem.RemoveDevice(device);
            settings.editorInputBehaviorInPlayMode = priorFocus;
            settings.backgroundBehavior = priorBackground;
            Cursor.lockState = priorCursor;
        }
    }

    public static IEnumerator GravityWellBendsAnAirborneStarBall()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.AttractThrow});
        var (kit, enemy, _) = ArrangeFighters(36f);
        var director = BoundaryMatchController.Instance;
        var victim = enemy.GetComponent<BoundaryPlayerState>();
        yield return Until(() => !victim.IsServerInvulnerable, "Wait for the combat spawn shield", 3f);
        var enemyBody = enemy.GetComponent<CapsuleCollider>();
        Vector3 eye = (Vector3)Server(kit, "GravityWellEye", Vector3.forward);
        Vector3 towardEnemy = (enemyBody.bounds.center - eye).normalized;
        Vector3 playerHit = (Vector3)Server(kit, "GravityWellAnchor", eye, towardEnemy);
        Assert.Less(Vector3.Distance(playerHit, enemyBody.ClosestPoint(playerHit)), .04f);
        Vector3 floorHit = (Vector3)Server(kit, "GravityWellAnchor", eye, Vector3.down);
        Assert.That(floorHit.y, Is.EqualTo(GameObject.Find("Controlled duel floor").GetComponent<Collider>().bounds.max.y).Within(.04f));
        var wall = new GameObject("Well aim facade").AddComponent<BoxCollider>();
        wall.gameObject.layer = 3;
        wall.transform.position = eye + Vector3.right * 32f;
        wall.size = new Vector3(1f, 8f, 8f);
        Physics.SyncTransforms();
        Vector3 wallHit = (Vector3)Server(kit, "GravityWellAnchor", eye, Vector3.right);
        Assert.That(wallHit.x, Is.EqualTo(wall.bounds.min.x).Within(.04f));
        wall.enabled = false;
        Object.Destroy(wall.gameObject);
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

        Assert.That(fields[8].siphon, Is.InRange(2, 4));
        for (int i = 1; i <= 2; i++)
        {
            var extra = chunks[looseSlot];
            extra.motion = CityChunkMotion.Stasis;
            extra.origin = anchor + Vector3.up * i;
            extra.velocity = Vector3.zero;
            extra.fighter = null;
            extra.seed += i;
            chunks[looseSlot + i] = extra;
        }
        yield return Until(() => fields[8].siphon == 4, "Well did not reach full debris charge", 2f);
        yield return null;
        var perimeter = rider.transform.Find("AttractThrow/Field perimeter").GetComponent<LineRenderer>();
        Assert.Greater(perimeter.startColor.b, perimeter.startColor.r, "Full well should glow purple");

        float before = victim.CurrentHealth;
        Vector3 target = enemy.GetComponent<CapsuleCollider>().bounds.center;
        double released = director.NetworkTime;
        Assert.IsFalse((bool)Server(kit, "ServerGravityWell", 0, anchor + Vector3.up * 500f, true));
        Assert.IsTrue((bool)Server(kit, "ServerGravityWell", 0, target, true));
        well = fields[8];
        Assert.IsTrue(well.launched, "The accepted release must launch before another simulation tick");
        Assert.That(well.launchTime, Is.EqualTo(released).Within(.01));
        Assert.IsFalse((bool)Server(kit, "ServerGravityWell", 0, target, true), "No duplicate volley");
        Assert.IsFalse((bool)Server(kit, "ServerGravityWell", ~0, target, true), "No mid-flight retargeting");
        Assert.That(Vector3.Dot(well.velocity, (target - anchor).normalized), Is.GreaterThan(.99f));
        Assert.AreEqual(4, chunks.Count(entry => entry.Value.motion == CityChunkMotion.Barrage &&
            entry.Value.aim == Vector3.zero), "Pooled kinetic shards must fill the volley to four");
        yield return Until(() => victim.CurrentHealth < before, "The swept barrage should hit the enemy", 1.5f);
        yield return ExpectDamage("GRAVITY WELL", before - victim.CurrentHealth);
        yield return Until(() => !fields.ContainsKey(8), "The volley and orb must expire", 2f);
        Assert.That(before - victim.CurrentHealth, Is.EqualTo(65f).Within(.02f),
            "Only captured debris scales the single hit per opponent");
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
        yield return Until(()=>second.Respawning && second.VoidRespawn,"Void fall did not enter rematerialization",5);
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
