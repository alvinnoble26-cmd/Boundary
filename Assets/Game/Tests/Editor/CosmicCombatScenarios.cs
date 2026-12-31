#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class ColiseumPlayScenarios
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private static bool CastField(PlayerAbilities kit, AbilityId id, int slot, Vector3 aim, bool alternate = false)
    {
        return (bool)typeof(PlayerAbilities).GetMethod("ServerCosmicCast",PrivateInstance)
            .Invoke(kit,new object[]{id,slot,aim,alternate});
    }

    private static PurrNet.SyncDictionary<int,CosmicFieldState> Fields(PlayerAbilities kit) =>
        (PurrNet.SyncDictionary<int,CosmicFieldState>)typeof(PlayerAbilities).GetField("cosmicFields",PrivateInstance).GetValue(kit);

    public static IEnumerator CoachDeployments()
    {
        yield return StartHost(liveCombat:true,tactical:new[] { AbilityId.AccretionJet,AbilityId.Charge,AbilityId.Magnetar });
        var cpu=Object.FindFirstObjectByType<BoundaryCpuController>();
        cpu.enabled=false;
        var bus=ColiseumHoverBus.Active;
        Assert.NotNull(bus);
        Vector3 initial=bus.Car(0).position;
        var kit=rider.GetComponent<PlayerAbilities>();
        var fields=Fields(kit);
        Place(rider,bus.Car(0).TransformPoint(new Vector3(0,ColiseumHoverBus.RoofHeight,0)));
        yield return new WaitForFixedUpdate();
        Assert.IsFalse(CastField(kit,AbilityId.LensingDome,0,Vector3.down),"Reject an unequipped cast");
        Assert.IsTrue(CastField(kit,AbilityId.AccretionJet,0,Vector3.down));
        Assert.IsFalse(CastField(kit,AbilityId.AccretionJet,0,Vector3.down),"No duplicate while armed");
        Assert.IsFalse(CastField(kit,AbilityId.WhiteDwarf,1,Vector3.down));
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,2,Vector3.down));
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,2,(Vector3.down+Vector3.right*0.18f).normalized));
        Assert.IsTrue(fields[5].paired);
        var jet = fields[7].first;
        yield return Until(()=>Vector3.Distance(initial,bus.Car(0).position)>0.7f,"Coach did not depart",6);
        foreach (int key in new[]{7,5})
        {
            var point=key == 7 ? jet : fields[key].first;
            Assert.AreEqual(1,point.support);
            Assert.IsTrue(point.TryResolve(rider.transform,cpu.transform,out var actual));
            Assert.Less(Vector3.Distance(actual,bus.Car(0).TransformPoint(point.point)),0.15f);
        }
        Assert.AreEqual(1,fields[5].second.support);
        yield return null;
        var arc = rider.transform.Find("Magnetar/Trajectory").GetComponent<LineRenderer>();
        Assert.IsTrue(arc.enabled && arc.positionCount>2);
        Assert.Greater(Vector3.Distance(arc.GetPosition(0),arc.GetPosition(arc.positionCount-1)),0.01f);
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,2,Vector3.forward));
        Assert.IsFalse(fields.ContainsKey(5));
        yield return Until(()=>!fields.ContainsKey(7),"Jet exceeded lifetime",12);
    }

    public static IEnumerator MagnetarBreaksWirePlatforms()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Base,AbilityId.Magnetar});
        var (kit,enemy,_) = ArrangeFighters(36);
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        var match=BoundaryMatchController.Instance;
        var victim=enemy.GetComponent<BoundaryPlayerState>();
        yield return Until(()=>!victim.IsServerInvulnerable,"Spawn immunity",4);
        Vector3 origin=rider.rb.position;
        BoxCollider Deck(Vector3 center)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.layer=3;
            go.transform.position=center;
            go.transform.localScale=new Vector3(3,.5f,3);
            var box=go.GetComponent<BoxCollider>();
            city.RegisterPanel(0,box,go.GetComponent<Renderer>());
            return box;
        }
        var first=Deck(origin+Vector3.left*32);
        var last=Deck(origin+Vector3.right*32);
        var middle=Deck(origin+Vector3.forward*12);
        var outside=Deck(origin+Vector3.forward*18);
        Physics.SyncTransforms();
        var eye=origin+Vector3.up*PlayerMovement.ScaleDistance(HollowAbility.EyeHeight);
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,(first.bounds.center-eye).normalized));
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,(last.bounds.center-eye).normalized));
        Server(kit,"ServerBase",origin,0,0);
        Place(enemy,origin+Vector3.forward*10);
        Physics.SyncTransforms();
        yield return null;
        yield return null;
        var edge=rider.transform.Find("Magnetar/Flux boundary").GetComponent<LineRenderer>();
        var wire=rider.transform.Find("Magnetar/Trajectory").GetComponent<LineRenderer>();
        Assert.That(Vector3.Distance(edge.GetPosition(0),wire.GetPosition(0)),Is.EqualTo(15f).Within(.01f));
        Assert.IsNotNull(Object.FindFirstObjectByType<CityBaseScreen>());
        var hp=victim.CurrentHealth;
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,Vector3.forward));
        Assert.IsFalse(first.enabled || last.enabled || middle.enabled);
        Assert.IsTrue(outside.enabled);
        Assert.IsNull(Object.FindFirstObjectByType<CityBaseScreen>());
        Assert.That(hp-victim.CurrentHealth,Is.EqualTo(30f).Within(.01f));
        var chunks=(PurrNet.SyncDictionary<int,CityChunkState>)typeof(BoundaryMatchController)
            .GetField("CityChunks",PrivateInstance).GetValue(match);
        Assert.Greater(chunks.Count,0);
        Assert.IsFalse(Fields(kit).ContainsKey(5));
    }

    public static IEnumerator MovingCoachComboAndTowerTether()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Charge,AbilityId.Magnetar,AbilityId.Teleport});
        var cpu=Object.FindFirstObjectByType<BoundaryCpuController>().GetComponent<PlayerMovement>();
        var car=ColiseumHoverBus.Active.Car(0);
        Vector3 roof=new Vector3(0,ColiseumHoverBus.RoofHeight,0);
        Place(rider,car.TransformPoint(roof));
        var kit=rider.GetComponent<PlayerAbilities>();
        var foe=cpu.GetComponent<BoundaryPlayerState>();
        var fields=Fields(kit);
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,Vector3.down));
        BoxCollider pane=null;
        var city=CityFractureWorld.InScene(rider.gameObject.scene);
        foreach(var box in city.GetComponentsInChildren<BoxCollider>())
            if (box.enabled && box.name=="Atrium glass cell") {pane=box;break;}
        Assert.NotNull(pane);
        var axis=pane.transform.TransformDirection(pane.transform.localScale.x<pane.transform.localScale.z?
            Vector3.right:Vector3.forward);
        Place(rider,pane.bounds.center-axis*3f-Vector3.up*(PlayerMovement.StandingCenterHeight+
            PlayerMovement.ScaleDistance(HollowAbility.EyeHeight)));
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,axis));
        var tether=fields[5];
        Assert.AreEqual(1,tether.first.support);
        Assert.GreaterOrEqual(tether.second.support,6);
        Assert.IsTrue(tether.second.TryResolve(rider.transform,cpu.transform,out var towerPoint));
        Assert.Less(Vector3.Distance(pane.ClosestPoint(towerPoint),towerPoint),0.3f);
        yield return new WaitForSeconds(2.25f);
        Assert.IsTrue(tether.first.TryResolve(rider.transform,cpu.transform,out var busPoint));
        Place(cpu,Vector3.Lerp(busPoint,towerPoint,0.5f)-Vector3.up*PlayerMovement.StandingCenterHeight);
        float hp=foe.CurrentHealth;
        Assert.IsTrue(CastField(kit,AbilityId.Magnetar,1,axis));
        Assert.That(hp-foe.CurrentHealth,Is.EqualTo(30f).Within(0.1f));
        yield return ExpectDamage("MAGNETAR FLUX", 30f);
    }

    public static IEnumerator ReservedFieldsAndWormholeAnchor()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Charge,AbilityId.AccretionJet,AbilityId.Teleport});
        var cpu=Object.FindFirstObjectByType<BoundaryCpuController>();
        cpu.enabled=false;
        var kit=rider.GetComponent<PlayerAbilities>();
        var fields=Fields(kit);
        Assert.IsFalse(CastField(kit,AbilityId.DarkMatter,0,Vector3.down));
        Assert.IsFalse(CastField(kit,AbilityId.LensingDome,1,Vector3.down));
        Assert.IsFalse(CastField(kit,AbilityId.Teleport,2,Vector3.forward,true));
        Assert.IsFalse(fields.ContainsKey(8));

        Vector3 entryVelocity = Vector3.right * 14f;
        Vector3 origin = rider.rb.position;
        rider.rb.linearVelocity = entryVelocity;
        var teleport = rider.GetComponent<TeleportAbility>();
        var cooldowns = (IDictionary)typeof(PlayerAbilities).GetField("serverAbilityCooldownEnds", PrivateInstance).GetValue(kit);
        var slots = (float[])typeof(PlayerAbilities).GetField("slotCooldownEnds", PrivateInstance).GetValue(kit);
        var equipped = (AbilityId?[])typeof(PlayerAbilities).GetField("slots", PrivateInstance).GetValue(kit);
        int slot = Array.IndexOf<AbilityId?>(equipped, AbilityId.Teleport);
        Assert.GreaterOrEqual(slot, 0);
        Server(kit, "ServerActivateAbility", AbilityId.Teleport, origin, Vector3.zero);
        Assert.IsFalse(kit.CityTeleportWinding);
        Assert.IsFalse(cooldowns.Contains(AbilityId.Teleport));
        Assert.LessOrEqual(slots[slot], Time.time);
        var obstruction = new GameObject("Wormhole wall").AddComponent<BoxCollider>();
        obstruction.transform.position = origin + Vector3.up * 20f;
        obstruction.size = new Vector3(20, 8, 20);
        Physics.SyncTransforms();
        Assert.IsTrue(teleport.TryPrepareWindup(origin + Vector3.right, Vector3.up, out _, out var end, out _));
        Assert.That(Vector3.Distance(end, origin + Vector3.up * 50f), Is.LessThan(.001f));

        Server(kit, "ServerActivateAbility", AbilityId.Teleport, origin, Vector3.up);
        Assert.IsTrue(rider.MovementSuppressed);
        obstruction.transform.position = end;
        Physics.SyncTransforms();
        yield return Until(() => !rider.MovementSuppressed, "Wormhole windup did not finish", 2);
        Assert.Greater(rider.GetComponent<CapsuleCollider>().bounds.min.y, obstruction.bounds.max.y - .01f);
        Assert.Less(rider.rb.position.y - origin.y, 58f);
        Object.Destroy(obstruction.gameObject);
        Assert.Greater((float)cooldowns[AbilityId.Teleport], Time.time);
        Assert.IsFalse(teleport.TryPrepareWindup(rider.rb.position, Vector3.up, out _, out _, out _));
        Assert.Greater(Vector3.Dot(rider.rb.linearVelocity, entryVelocity.normalized), 8f);
        yield return Until(() => slots[slot] > Time.time, "Owner did not receive Wormhole cooldown", 2);
    }
    public static IEnumerator EchoRecallAndTimeout()
    {
        yield return StartHost(liveCombat:true,tactical:new[]{AbilityId.Echo});
        var (kit, _, _) = ArrangeFighters(30);
        yield return new WaitForSeconds(5.2f);
        Vector3 historical = rider.rb.position;
        var button = ((UnityEngine.UI.Button)Server(kit,"GetAbilityButton",0)).GetComponent<AbilityReleaseButton>();
        var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { pointerId = 73 };
        button.OnPointerDown(pointer);
        yield return Until(() => Object.FindFirstObjectByType<EchoShadow>(), "Missing owner shadow", 1);
        bool Playing(AudioClip clip) => clip && Array.Exists(Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None),
            source => source.clip == clip && source.isPlaying);
        Assert.IsTrue(Playing(ColiseumAudio.Bank.echoActivate));
        button.OnPointerUp(pointer);
        rider.rb.position += Vector3.right * 8;
        yield return new WaitForSeconds(.2f);
        var shadow = Object.FindFirstObjectByType<EchoShadow>();
        Assert.Less(Vector3.Distance(shadow.transform.position, historical), 1);
        Assert.Greater(shadow.GetComponentsInChildren<MeshRenderer>().Length, 0);
        Vector3 intermediate = rider.rb.position;
        yield return Until(() => Vector3.Distance(shadow.transform.position, intermediate) < 1,
            "Shadow stayed at the first press instead of following the five-second history", 7);
        rider.rb.position += Vector3.right * 5;
        yield return new WaitForFixedUpdate();
        Vector3 entryVelocity = new Vector3(11f, 2f, -4f);
        rider.rb.linearVelocity = entryVelocity;
        Assert.IsTrue(CastField(kit, AbilityId.Echo, 0, Vector3.forward));
        Assert.Less(Vector3.Distance(rider.rb.position, intermediate), 1);
        Assert.AreEqual(entryVelocity, rider.rb.linearVelocity);
        yield return Until(() => Playing(ColiseumAudio.Bank.echoRecall), "Missing recall sound", 1);
        Assert.IsFalse(CastField(kit, AbilityId.Echo, 0, Vector3.forward));
        yield return new WaitForSeconds(10.2f);
        Assert.IsTrue(CastField(kit, AbilityId.Echo, 0, Vector3.forward));
        yield return Until(() => Object.FindFirstObjectByType<EchoShadow>(), "Missing second Echo shadow", 1);
        double opened = BoundaryMatchController.Instance.NetworkTime;
        yield return Until(() => Playing(ColiseumAudio.Bank.echoExpire), "Missing expiry sound", 15);
        yield return Until(() => !Object.FindFirstObjectByType<EchoShadow>(), "Expired shadow did not fade", 16);
        Assert.That(BoundaryMatchController.Instance.NetworkTime - opened, Is.InRange(9.8, 11.0));
        Assert.IsFalse(CastField(kit, AbilityId.Echo, 0, Vector3.forward));
    }

}
#endif
