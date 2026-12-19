using System.Collections.Generic;
using UnityEngine;

// Each arc is a crooked street. Radial alleys join each street to the next one inward.
internal static class LanternCityLayout
{
    internal struct Court
    {
        public Vector3 center;
        public float yaw;
        public int previous, inward;
        public Quaternion Rotation => Quaternion.Euler(0,yaw,0);
    }

    internal static readonly Court[] Courts = Plan();
    internal const float Gap = 6f;
    internal const float GalleryHeight = 6f;

    internal static bool IsMegastructure(int sector) =>
        sector==0 || sector==1 || sector==4 || sector==10 || sector==16 || sector==24 || sector==32;

    internal static string SectorName(int sector) => sector==0 ? "Magenta Sphere Station" :
        sector==1 ? "Cyan Tower" : sector==4 ? "Orange Terminus" : "Sector "+sector;

    internal static float CrosswalkZ(float deckY) => deckY==-14f || deckY==0f ? 3.6f : -3.6f;

    internal static Vector3 CrossingOffset(int a,int b)
    {
        // A full jump reaches above the underside of the upper Orange Skybridge.
        // Both lips use the same city-space shift so the mid-level jump clears it.
        if (Mathf.Min(a,b)!=0 || Mathf.Max(a,b)!=4) return Vector3.zero;
        return Vector3.Cross((Courts[4].center-Courts[0].center).normalized,Vector3.up)*8f;
    }

    private static Court[] Plan()
    {
        var courts=new List<Court> {new Court { previous=-1,inward=-1 }};
        int[] counts={6,12,18};
        int lastStart=0,lastCount=1;
        for(int street=0;street<counts.Length;street++)
        {
            int start=courts.Count,count=counts[street];
            for(int j=0;j<count;j++)
            {
                float angle=(j+0.47f*(street%2)+0.10f*Mathf.Sin(j*1.7f+street))*2*Mathf.PI/count;
                float r=(street+1)*68f+3f*Mathf.Sin(angle*3+street);
                Vector3 p=new Vector3(Mathf.Cos(angle)*r,0,Mathf.Sin(angle)*r);
                int closest=lastStart;
                for(int k=lastStart+1;k<lastStart+lastCount;k++)
                    if((p-courts[k].center).sqrMagnitude<(p-courts[closest].center).sqrMagnitude) closest=k;
                courts.Add(new Court {center=p,yaw=courts.Count==1 || courts.Count==4 ? 0f : -angle*Mathf.Rad2Deg+12f*Mathf.Sin(j+street),
                    previous=start+(j+count-1)%count,inward=closest});
            }
            lastStart=start; lastCount=count;
        }
        return courts.ToArray();
    }

    internal static Vector3 Landing(Vector3 point)
    {
        point.y=0;
        Court nearest=Courts[0];
        float best=float.MaxValue;
        foreach(Court c in Courts)
        {
            float distance=(point-c.center).sqrMagnitude;
            if(distance>=best) continue;
            nearest=c; best=distance;
        }
        return nearest.center+nearest.Rotation*new Vector3(-16.5f,PlayerMovement.StandingCenterHeight+0.15f,0);
    }
}
