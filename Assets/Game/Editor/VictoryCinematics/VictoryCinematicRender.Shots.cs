using UnityEngine;

internal sealed partial class VictoryCinematicRender
{
    private void Beard(float t)
    {
        float move = Ease(t, 0, 3);
        Shot(Vector3.Lerp(new Vector3(1.53f, 1.52f, 2.28f), new Vector3(-.42f, 1.31f, 1.76f), move),
            Vector3.Lerp(new Vector3(0, 1.12f, .16f), new Vector3(.025f, 1.10f, .27f), move), 33);
        float sweep = Ease(t, .88f, 2.54f);
        spot.transform.position = new Vector3(Mathf.Lerp(-.9f, .55f, sweep), 1.21f, .88f);
        spot.color = new Color(.71f,.85f,1f);
        spot.intensity = .24f * Ease(t, .91f, 1.65f) * (1-Ease(t, 2.20f, 2.73f));
        spot.range = .74f;
        float reflectionX = Mathf.Lerp(-.21f, .17f, sweep);
        float reflectionZ = .451f + .102f*Mathf.Sqrt(1-Mathf.Pow(reflectionX/.25f,2));
        visorSweep.gameObject.SetActive(t > .90f && t < 2.62f);
        visorSweep.SetPositionAndRotation(new Vector3(reflectionX, 1.093f, reflectionZ), camera.transform.rotation);
        visorSweep.localScale = new Vector3(.18f,.072f,1);
        visorSweepMaterial.SetFloat("_GlintPower", Ease(t,.90f,1.44f)*(1-Ease(t,2.02f,2.62f)));

        const float peak = 1.9f;
        float intensity = t <= peak ? Ease(t, 1.81f, peak) : Mathf.Exp(-(t-peak)*13);
        glint.gameObject.SetActive(intensity > .007f);
        glintMaterial.SetFloat("_GlintPower", intensity);
        glint.SetPositionAndRotation(new Vector3(-.039f, 1.094f, .551f), camera.transform.rotation);
        glint.localScale = Vector3.one * Mathf.Lerp(.17f, .28f, intensity);
    }

    private void SunDucker(float t)
    {
        const float release = .63f;
        const float impact = 2.63f;
        float travel = Progress(t, release, impact);
        float pan = Ease(t, .27f, 3.45f);
        float flightFraming = Mathf.Sin(Mathf.PI*travel);
        Shot(Vector3.Lerp(new Vector3(3.20f, 1.77f, 3.98f), new Vector3(1.36f, 1.56f, 4.80f), pan),
            new Vector3(Mathf.Lerp(.32f,.76f,pan), 1.27f + .77f*flightFraming, -.08f),
            Mathf.Lerp(40, 36, Ease(t, impact, 3.75f)) + 5*flightFraming);

        var landing = new Vector3(1.53f, .004f, .36f);
        Quaternion planted = Quaternion.Euler(0, 0, 180);
        if (t < impact)
        {
            float heading = Mathf.Lerp(0, 574, travel*(1.15f-.15f*travel));
            Quaternion flight = Quaternion.AngleAxis(heading, Vector3.forward) *
                Quaternion.Slerp(swordStartRotation, Quaternion.Euler(0, 0, -34), travel);
            Vector3 airborne = Vector3.Lerp(swordStart, landing - planted * (Vector3.up * bladeTip), travel);
            airborne += new Vector3(.37f, 1.32f, -.29f) * (4 * travel * (1-travel));
            sword.SetPositionAndRotation(airborne, flight);
        }
        else
        {
            float elapsed = t-impact;
            float quiver = 7.5f*Mathf.Exp(-elapsed*7.6f)*Mathf.Sin(elapsed*74f);
            Quaternion rotation = planted * Quaternion.Euler(quiver*.38f, 0, quiver);
            sword.SetPositionAndRotation(landing-rotation*(Vector3.up*bladeTip), rotation);
        }

        spot.color = new Color(1,.31f,.075f);
        spot.transform.position = sword.TransformPoint(Vector3.up*.65f);
        spot.intensity = 1.45f + 4.2f * (t < impact ? 0 : Mathf.Exp(-(t-impact)*19f));
        Scatter(t-impact, landing, 1f);
    }

    private void Turtle(float t)
    {
        const float launch = .67f;
        const float impact = 2.07f;
        float normalY = RestHeight;
        float crouch = Ease(t, .18f, .56f) * (1-Ease(t, .58f, launch));
        float flight = Progress(t, launch, impact);
        float height = 1.84f * 4 * flight * (1-flight);
        float yaw = 360 * Ease(t, launch, 1.96f);
        float tilt = 26*Mathf.Sin(flight*2*Mathf.PI) * Mathf.Sin(flight*Mathf.PI);
        float settle = Ease(t, impact, impact+.09f) * (1-Ease(t, impact+.09f, impact+.26f));
        actor.SetPositionAndRotation(new Vector3(-.14f*flight, normalY+height-.12f*crouch-.065f*settle, 0),
            Quaternion.Euler(-7*crouch+tilt+5*settle, yaw, -tilt*.33f));
        float follow = height*.32f;
        float move = Ease(t, 0, 3);
        Shot(new Vector3(Mathf.Lerp(2.04f, 1.48f, move), 1.01f + follow, 4.64f),
            new Vector3(-.05f, 1.26f + height*.49f, 0), 43+height*2.2f);
        Scatter(t-impact, new Vector3(-.14f,.005f,0), 1.13f);
    }

    // Capture once because bounds on a spinning object change throughout the shot.
    private float RestHeight => originalActorY ??= actor.position.y;
    private float? originalActorY;

    private void Scatter(float elapsed, Vector3 impact, float power)
    {
        for (int index = 0; index < debris.Length; index++)
        {
            Transform shard = debris[index];
            float life = .58f + .39f * ((index * 7 % 17) / 17f);
            bool active = elapsed >= 0 && elapsed < life;
            shard.gameObject.SetActive(active);
            if (!active) continue;
            float angle = index * 2.39996f;
            float speed = power * (.64f + .12f*(index % 7));
            float arc = Mathf.Abs(Mathf.Sin(elapsed * (12+index%4))) * Mathf.Exp(-elapsed*6);
            Vector3 away = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            shard.position = impact + away*(.13f + speed*(1-Mathf.Exp(-elapsed*3))) +
                Vector3.up*(.025f + arc*(.18f+.04f*(index%5)));
            shard.rotation = Quaternion.Euler(index*71+elapsed*355, index*43, elapsed*430);
            shard.localScale = new Vector3(.08f,.050f,.063f) *
                (.62f+.15f*(index%7)) * (1-Ease(elapsed,life-.22f,life));
        }
        for (int index = 0; index < powder.Length; index++)
        {
            Transform cloud = powder[index];
            float age = elapsed - index*.012f;
            cloud.gameObject.SetActive(age > 0 && age < .59f);
            if (!cloud.gameObject.activeSelf) continue;
            Vector3 away = Quaternion.Euler(0,index * 51.4f,0)*Vector3.forward;
            float expansion = 1-Mathf.Exp(-age*6);
            cloud.SetPositionAndRotation(impact + away*(.04f+power*.49f*expansion) +
                Vector3.up*(.045f+.09f*expansion), camera.transform.rotation);
            cloud.localScale = new Vector3(.15f+.48f*expansion,.065f+.24f*expansion,1);
            Material dust = cloud.GetComponent<Renderer>().sharedMaterial;
            dust.SetFloat("_Seconds", age + index*1.63f);
            dust.SetFloat("_GlintPower", .56f * Ease(age,0,.058f)*(1-Ease(age,.075f,.59f)));
        }
    }

    private void Stripes(float t)
    {
        const float release = 4.06f;
        const float absorption = 5.56f;
        const float eruption = 6.24f;
        const float rearCut = 4.43f;
        float voidMix = Ease(t, .13f, 1.45f);
        float formation = Ease(t, 1.26f, 3.38f);
        float destination = Ease(t, 2.68f, 3.87f);
        float travel = Progress(t, release, absorption);
        float absorbed = Ease(t, 5.23f, absorption);
        float explosion = t >= eruption ? Progress(t, eruption-.014f, 7.68f) : 0;
        float lean = Ease(t, 3.54f, release) * (1-Ease(t, release, 4.39f));

        actor.position = new Vector3(-.14f*lean, RestHeight+.11f*voidMix, .06f*lean);
        actor.rotation = Quaternion.Euler(1.3f*voidMix, -16*Ease(t,2.30f,4.1f)-12*lean, 11*lean);
        platform.transform.position = Vector3.down * (3.5f * voidMix);
        platform.SetActive(voidMix < .87f);
        key.intensity = Mathf.Lerp(2.25f, .07f, voidMix);
        fill.intensity = Mathf.Lerp(.83f, .35f, voidMix);
        rim.intensity = Mathf.Lerp(2.2f, .41f, voidMix);
        rim.color = Color.Lerp(new Color(.38f,.62f,1), new Color(.59f,.38f,1), voidMix);

        if (t < rearCut)
        {
            float pullback = Ease(t, .6f, 3.65f);
            Shot(Vector3.Lerp(new Vector3(1.88f,1.48f,3.15f), new Vector3(2.65f,1.86f,5.6f),pullback),
                Vector3.Lerp(new Vector3(0,1.18f,.05f), new Vector3(-1.70f,1.57f,.14f),pullback),
                Mathf.Lerp(34,41,pullback));
        }
        else
        {
            float still = Ease(t, rearCut, 7.7f);
            Shot(Vector3.Lerp(new Vector3(2.5f,1.94f,-4.56f),new Vector3(2.42f,1.95f,-4.48f),still),
                new Vector3(-1.95f,1.64f,.21f), 43);
        }

        Vector3 seed = new Vector3(-1.26f,1.48f,.93f) + Vector3.up * (.17f*formation);
        float acceleration = Mathf.Pow(travel,.85f);
        Vector3 solar = Vector3.Lerp(seed, holeWorld, acceleration) +
            Vector3.up * (.63f * Mathf.Sin(Mathf.PI*travel));
        float size = Mathf.Lerp(.028f,.79f,formation) * (1-.94f*absorbed);
        bool starVisible = t >= 1.26f && t < absorption;
        sun.gameObject.SetActive(starVisible);
        corona.gameObject.SetActive(starVisible);
        sun.position = solar;
        sun.localScale = Vector3.one*size;
        sun.rotation = Quaternion.Euler(13, t*34, 6);
        corona.SetPositionAndRotation(solar + camera.transform.forward * size*.29f, camera.transform.rotation);
        corona.localScale = Vector3.one * (size*2.85f);
        sunMaterial.SetFloat("_Seconds", t);
        coronaMaterial.SetFloat("_Seconds", t);

        spot.transform.position = t < absorption ? solar : new Vector3(-2.1f,2f,.6f);
        spot.color = new Color(1,.48f,.16f);
        spot.range = 8;
        spot.intensity = starVisible ? 7.4f * formation * (1-absorbed)
            : explosion > 0 ? 22 * Mathf.Exp(-explosion*4.2f) : 0;
        rim.intensity += explosion > 0 ? 2.1f * Mathf.Exp(-explosion*2.5f) : 0;
        rim.color = Color.Lerp(rim.color, new Color(.74f,.71f,1), explosion > 0 ? .78f : 0);

        Vector3 projection = camera.WorldToViewportPoint(holeWorld);
        backdrop.SetVector("_Hole", new Vector4(projection.x, projection.y));
        backdrop.SetFloat("_Radius", t < rearCut ? .071f : .091f);
        backdrop.SetFloat("_Void", voidMix);
        backdrop.SetFloat("_Open", destination);
        backdrop.SetFloat("_Blast", explosion);
    }
}
