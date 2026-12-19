using NUnit.Framework;
using UnityEngine;

public sealed class AlienTransitTests
{
    [TestCase(0)]
    [TestCase(1)]
    public void ServerScheduleDwellsAtBothStationsAndRepeatsForLateObservers(int line)
    {
        double phase=line*(AlienTransit.TravelSeconds+AlienTransit.DwellSeconds);
        Vector3 first=AlienTransit.Stop(line,false);
        Vector3 second=AlienTransit.Stop(line,true);
        Assert.That(Vector3.Distance(first,second),Is.GreaterThan(50));
        Assert.AreEqual(first,AlienTransit.PositionAt(line,phase+1.5d));
        Assert.AreEqual(first,AlienTransit.PositionAt(line,phase+AlienTransit.DwellSeconds));
        Assert.AreEqual(second,AlienTransit.PositionAt(line,phase+AlienTransit.DwellSeconds+AlienTransit.TravelSeconds+1.5d));
        double travelMid=phase+AlienTransit.DwellSeconds+AlienTransit.TravelSeconds*0.5;
        Vector3 position=AlienTransit.PositionAt(line,travelMid);
        Assert.Less(Vector3.Distance((first+second)*0.5f,position),0.001f);
        Assert.AreEqual(position,AlienTransit.PositionAt(line,travelMid+AlienTransit.CycleSeconds*2000));
        Assert.AreEqual(first,AlienTransit.PositionAt(line,phase+AlienTransit.CycleSeconds));
    }

    [Test]
    public void HeadlessCarsHaveStandableRoofsReachableFinsAndOpenShotLanes()
    {
        GameObject city=new GameObject("Transit physics test");
        city.transform.position=Vector3.up*7000;
        try
        {
            AlienTransit.Install(city.transform,false,null);
            AlienTransit.Install(city.transform,false,null);
            var cars=city.GetComponentsInChildren<Rigidbody>();
            Assert.AreEqual(2,cars.Length);
            Assert.IsEmpty(city.GetComponentsInChildren<Renderer>());
            Physics.SyncTransforms();
            foreach (var car in cars)
            {
                Vector3 center=car.position;
                Assert.IsTrue(Physics.Raycast(center+Vector3.up*1.4f,Vector3.down,out RaycastHit deck,2,1<<3));
                Assert.AreEqual("Cabin deck",deck.collider.name);
                Assert.IsTrue(Physics.Raycast(center+Vector3.up*(AlienTransit.RoofHeight+1),Vector3.down,out RaycastHit roof,1.2f,1<<3));
                Assert.AreEqual("Cabin roof",roof.collider.name);
                // Through the middle and along the full length of each open side.
                Assert.IsFalse(Physics.Linecast(center+Vector3.up*1.8f-Vector3.forward*6,center+Vector3.up*1.8f+Vector3.forward*6,1<<3));
                Assert.IsFalse(Physics.Linecast(center+Vector3.up*2.1f-Vector3.right*7,center+Vector3.up*2.1f+Vector3.right*7,1<<3));
                Assert.IsTrue(AlienTransit.Supports(center,deck.point));
                Assert.IsTrue(AlienTransit.Supports(center,roof.point));
                Assert.IsFalse(AlienTransit.Supports(center,center+Vector3.up));
                Assert.IsFalse(AlienTransit.Supports(center,center+Vector3.forward*3.7f));
            }
            for(int line=0; line<AlienTransit.LineCount; line++)
                foreach(bool outer in new[]{false,true})
                {
                    float towardsStation=line==0 ? -1 : 1;
                    Vector3 platform=city.transform.TransformPoint(AlienTransit.Stop(line,outer))+Vector3.forward*towardsStation*3.7f;
                    Assert.IsTrue(Physics.Raycast(platform+Vector3.up,Vector3.down,out var hit,1.1f,1<<3));
                    Assert.AreEqual(outer ? "Terminal dock" : "Interchange dock",hit.collider.name);
                }
        }
        finally { Object.DestroyImmediate(city); }
    }
}
