#if UNITY_EDITOR && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PurrNet;
using PurrNet.Transports;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class VoidFlagshipNetworkFixture
{
    private const BindingFlags Private = BindingFlags.Instance|BindingFlags.NonPublic;

    public static IEnumerator Run(GameObject ship)
    {
        // A prior Menu run may still own the persistent offline singleton.
        if (NetworkManager.main)
        {
            Assert.IsTrue(NetworkManager.main.isOffline);
            Object.Destroy(NetworkManager.main.gameObject);
            yield return null;
        }
        var root=new GameObject("Flagship test network");
        root.SetActive(false);
        var network=root.AddComponent<NetworkManager>();
        var config=new SerializedObject(network);
        config.FindProperty("_startServerFlags").intValue=0;
        config.FindProperty("_startClientFlags").intValue=0;
        config.FindProperty("_transport").objectReferenceValue=root.AddComponent<LocalTransport>();
        foreach(var setting in new[]{("_networkPrefabs","be2f6502d02d7469bae40247a8013673"),
            ("_networkAssets","2ec4d0b2415f8466986c7d139d906552"),("_networkRules","d8799083b96579a42b8b2d03e4ceae98"),
            ("_visibilityRules","8f014a5bd8dc68646a2a3c0b18c5bbd8")})
            config.FindProperty(setting.Item1).objectReferenceValue =
                AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(setting.Item2));
        config.ApplyModifiedPropertiesWithoutUndo();
        root.SetActive(true);
        var arena=new GameObject("Flagship verification arena");
        GameObject director=null, observer=null;
        try
        {
            network.StartServer();
            yield return null;
            var prefab=Resources.Load<GameObject>("Boundary/BoundaryMatchDirector");
            director=Object.Instantiate(prefab);
            NetworkIdentity.Spawn(director,prefab,network);
            yield return null;
            var match=director.GetComponent<BoundaryMatchController>();
            Assert.IsTrue(match.isServer && match.isSpawned,"Real PurrNet server director");
            typeof(BoundaryMatchController).GetField("roundStarted",Private).SetValue(match,true);
            var city=arena.AddComponent<CityFractureWorld>();
            var controller=ship.GetComponent<VoidFlagshipController>();
            typeof(CityFractureWorld).GetProperty("Flagship",Private).SetValue(city,controller);
            city.CompleteRegistration(false);
            var parts=ship.GetComponentsInChildren<VoidFlagshipDestructiblePart>();
            var slab=parts.Single(p=>p.name.Contains("Port4_"));
            var ring=parts.Single(p=>p.name.Contains("UpperContainment1_"));
            RaycastHit Contact(Collider collider)
            {
                Bounds b=collider.bounds;
                for(int x=0;x<13;x++)
                for(int z=0;z<13;z++)
                {
                    Vector3 origin=new Vector3(Mathf.Lerp(b.min.x,b.max.x,(x+.5f)/13),b.max.y+1,
                        Mathf.Lerp(b.min.z,b.max.z,(z+.5f)/13));
                    if (!collider.Raycast(new Ray(origin,Vector3.down),out var hit,b.size.y+2)) continue;
                    if (Physics.Raycast(hit.point+hit.normal*.05f,-hit.normal,out var first,.1f,1<<3) &&
                        first.collider==collider) return hit;
                }
                throw new AssertionException("No exposed face on "+collider.name);
            }
            int Strike(RaycastHit hit) => match.ServerFracture(CityImpactKind.Slice,hit.point,-hit.normal,45,null,0);
            var core=ship.transform.Find("Core_Indestructible_FlightDeck").GetComponent<MeshCollider>();
            var deckHit=Contact(core);
            for(int i=0;i<5;i++) Assert.AreEqual(1,Strike(deckHit));
            Assert.IsTrue(core.enabled);
            var slabHit=Contact(slab.GetComponent<Collider>());
            var ringHit=Contact(ring.GetComponent<Collider>());
            var anchor=CosmicAttachment.Capture(ringHit.point,ringHit.collider,arena.transform,null);
            Assert.IsTrue(anchor.TryResolve(arena.transform,null,out _));
            for(int tier=1;tier<=3;tier++)
            {
                Assert.AreEqual(1,Strike(slabHit)); Assert.AreEqual(tier,slab.Tier);
                Assert.AreEqual(1,Strike(ringHit)); Assert.AreEqual(tier,ring.Tier);
            }
            Assert.IsFalse(anchor.TryResolve(arena.transform,null,out _),"A broken arc releases its grapple");
            Assert.IsFalse(slab.GetComponent<Collider>().enabled);
            Assert.IsFalse(ring.GetComponent<Collider>().enabled);
            Assert.IsTrue(core.Raycast(new Ray(deckHit.point+deckHit.normal,-deckHit.normal),out _,2));
            var shards=ship.GetComponentsInChildren<MeshFilter>(true).Where(m=>m.name=="Pooled flagship shard").ToArray();
            Assert.AreEqual(30,shards.Length);
            Assert.AreEqual(10,shards.Count(m=>m.gameObject.activeSelf));
            var step=(Action<float>)Delegate.CreateDelegate(typeof(Action<float>),controller,
                typeof(VoidFlagshipController).GetMethod("StepDebris",Private));
            step(.02f);
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<120;i++) step(1f/60);
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.AreEqual(0,allocated,"Managed debris simulation and recycling");
            Assert.IsTrue(shards.All(m=>!m.gameObject.activeSelf));
            // A newly bound observer receives the exact PurrNet rows without a live break.
            observer=Object.Instantiate(Resources.Load<GameObject>("Boundary/VoidFlagship"));
            var other=observer.GetComponent<VoidFlagshipController>();
            typeof(VoidFlagshipController).GetMethod("Configure",Private).Invoke(other,new object[]{true});
            var rows=(SyncDictionary<int,CityPanelState>)typeof(BoundaryMatchController).GetField("CityPanels",Private).GetValue(match);
            foreach(var row in rows)
                typeof(VoidFlagshipController).GetMethod("ApplyRow",Private).Invoke(other,new object[]{row.Key,row.Value,false});
            Assert.AreEqual(2,other.GetComponentsInChildren<VoidFlagshipDestructiblePart>().Count(p=>p.Tier==3));
            Assert.IsFalse(other.GetComponentsInChildren<MeshFilter>().Any(m=>m.name=="Pooled flagship shard"));
            typeof(BoundaryMatchController).GetMethod("ServerResetFractures",Private).Invoke(match,null);
            Assert.IsTrue(parts.All(p=>p.Tier==0 && p.GetComponent<Collider>().enabled));
            Assert.AreEqual(0,rows.Count);
            Object.DestroyImmediate(observer);
            observer = null;
            // Exercise the actual Star Ball sweep and bounce against an exposed hull face.
            object[] motion = { slabHit.point+slabHit.normal*1.8f,-slabHit.normal*40,
                StarMatchState.BallRadius,.05f,true };
            typeof(BoundaryMatchController).GetMethod("MoveObjective",Private).Invoke(match,motion);
            Assert.AreEqual(1,slab.Tier);
            Assert.Greater(Vector3.Dot((Vector3)motion[1],slabHit.normal),0);
            var swept=typeof(BoundaryMatchController).GetMethod("ServerFracture",Private);
            object[] charge={CityImpactKind.Charge,slabHit.point+slabHit.normal*ChargeAbility.ProjectileRadius,
                -slabHit.normal,44f,null,10f,slabHit.collider,slabHit.point};
            Assert.AreEqual(1,swept.Invoke(match,charge));
            Assert.AreEqual(2,slab.Tier);
            Assert.AreEqual(1,match.ServerFracture(CityImpactKind.Hollow,slabHit.point+slabHit.normal*.5f,
                -slabHit.normal,65,null,1));
            Assert.AreEqual(3,slab.Tier);
            var seam=(Vector3)ring.GetType().GetProperty("SeamPosition",Private).GetValue(ring);
            var pulse=controller.GetType().GetMethod("VoidPulse",Private);
            for (int i=0;i<2;i++) pulse.Invoke(controller,new object[]{match,seam+Vector3.down*3});
            Assert.AreEqual(1,ring.Tier,"Void accumulates falloff damage on exposed armor");
        }
        finally
        {
            if(observer) Object.DestroyImmediate(observer);
            Object.DestroyImmediate(arena);
            if(director) Object.DestroyImmediate(director);
            network.StopServer();
            Object.DestroyImmediate(root);
        }
    }
}
#endif
