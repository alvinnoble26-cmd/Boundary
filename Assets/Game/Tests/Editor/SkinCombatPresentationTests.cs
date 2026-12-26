using NUnit.Framework;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class SkinCombatPresentationTests
{
    private const string Bank = "Boundary/SolarBlaster/";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

    [TestCase("burponaut")]
    [TestCase("flipshred")]
    [TestCase("solmolt")]
    public void ReceiverAndArmPreserveSocketsAndHaveNoPhysics(string id)
    {
        foreach (string suffix in new[] { "", "Arm" })
        {
            var asset = Resources.Load<GameObject>(Bank+id+suffix);
            Assert.IsNotNull(asset,id+suffix);
            var root = Object.Instantiate(asset).transform;
            try
            {
                Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true));
                Assert.IsEmpty(root.GetComponentsInChildren<Rigidbody>(true));
                var forward = root.Find("ForwardAxis").position-root.position;
                var up = root.Find("UpAxis").position-root.position;
                Assert.That(Vector3.Angle(forward,up),Is.EqualTo(90f).Within(.05f));
                root.rotation = Quaternion.Inverse(Quaternion.LookRotation(forward,up))*root.rotation;
                var parts = root.GetComponentsInChildren<MeshFilter>(true);
                Assert.AreEqual(suffix == "" ? 3 : 1,parts.Length);
                foreach (var part in parts)
                    Assert.IsTrue(part.sharedMesh.HasVertexAttribute(VertexAttribute.Color),part.name);
                if (suffix != "") continue;
                Assert.IsNotNull(root.Find("Port"));
                Assert.IsNotNull(root.Find("Starboard"));
                Assert.Less(Vector3.Distance(root.Find("Cell").position-root.position,new Vector3(0,.114f,-.123f)),.001f);
                Assert.Less(Vector3.Distance(root.Find("Bore").position-root.position,new Vector3(0,.04f,.782f)),.001f);
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
            }
        }
    }

    [TestCase("Boundary/SkinCombat")]
    [TestCase("Boundary/StarBowSurface")]
    public void PresentationShadersCompile(string path)
    {
        var shader = Resources.Load<Shader>(path);
        Assert.IsNotNull(shader);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
    }

    [TestCase("burponaut")]
    [TestCase("flipshred")]
    [TestCase("solmolt")]
    public void ReceiverArticulatesWithoutMovingTheStarOrMuzzle(string id)
    {
        var root = new GameObject("Equipment fixture");
        // Supply inactive grip anchors instead of building a live audio/camera rig.
        root.SetActive(false);
        var type = typeof(PlayerAbilities).Assembly.GetType("StarBowView",true);
        var view = root.AddComponent(type);
        var finish = new Material(Resources.Load<Shader>("Boundary/StarBowSurface"));
        var fallback = new Material(Shader.Find("Sprites/Default"));
        try
        {
            type.GetField("casing",Instance).SetValue(view,finish);
            type.GetField("armMaterial",Instance).SetValue(view,fallback);
            foreach (string arm in new[] { "trigger", "support" })
            {
                var grip = new GameObject(arm,typeof(MeshFilter),typeof(MeshRenderer)).transform;
                grip.SetParent(root.transform,false);
                type.GetField(arm,Instance).SetValue(view,grip);
            }
            type.GetMethod("SetSkin",Instance).Invoke(view,new object[] { id });
            Assert.IsNotNull(root.transform.Find("support/Gauntlet"));
            Assert.IsNotNull(root.transform.Find("trigger/Gauntlet"));
            Transform model = root.transform.Find("Receiver");
            Vector3 chamber = model.Find("Cell").position, muzzle = model.Find("Bore").position;
            Transform port = model.Find("Port");
            var animate = type.GetMethod("AnimateReceiver",Instance);
            type.GetField("loadedAt",Instance).SetValue(view,Time.time);
            animate.Invoke(view,new object[] { true,0f });
            Quaternion folded = port.localRotation;
            Vector3 docked = port.localPosition;
            type.GetField("strength",Instance).SetValue(view,1f);
            animate.Invoke(view,new object[] { true,0f });
            if (id == "burponaut")
                Assert.That(root.transform.Find("trigger").localScale.x,Is.EqualTo(.195f).Within(.001f));
            else if (id == "flipshred")
                Assert.Greater(Quaternion.Angle(folded,port.localRotation),70f);
            else
                Assert.Greater(Vector3.Distance(docked,port.localPosition),.0001f);
            Assert.AreEqual(chamber,model.Find("Cell").position);
            Assert.AreEqual(muzzle,model.Find("Bore").position);
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(finish);
            Object.DestroyImmediate(fallback);
        }
    }

    [Test]
    public void InterruptedMoltRestoresVisibilityWithoutResettingMatchEnergy()
    {
        var root = new GameObject("Molt fixture",typeof(MeshFilter),typeof(MeshRenderer));
        root.SetActive(false);
        try
        {
            var renderer = root.GetComponent<MeshRenderer>();
            var properties = new MaterialPropertyBlock();
            properties.SetFloat("_Energy",.42f);
            renderer.SetPropertyBlock(properties);
            var teleport = root.AddComponent<TeleportAbility>();
            var type = typeof(TeleportAbility);
            type.GetField("moltParts",Instance).SetValue(teleport,new[] { renderer });
            type.GetField("moltBlock",Instance).SetValue(teleport,new MaterialPropertyBlock());
            type.GetMethod("SetMolt",Instance).Invoke(teleport,new object[] { .8f });
            renderer.GetPropertyBlock(properties);
            Assert.AreEqual(.8f,properties.GetFloat("_MoltDissolve"));
            type.GetMethod("OnDisable",Instance).Invoke(teleport,null);
            renderer.GetPropertyBlock(properties);
            Assert.AreEqual(0f,properties.GetFloat("_MoltDissolve"));
            Assert.AreEqual(.42f,properties.GetFloat("_Energy"));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void EveryCueIsAShortMonoEffect()
    {
        foreach (var skin in new[] { "burponaut", "flipshred", "solmolt" })
            foreach (var cue in new[] { "Load", "Fire", "Dash" })
                CheckCue(skin+cue);
        CheckCue("flipshredGrapple");
        CheckCue("flipshredSlice");
        CheckCue("solmoltArrive");
    }

    private static void CheckCue(string id)
    {
        var clip = Resources.Load<AudioClip>(Bank+id);
        Assert.IsNotNull(clip,id);
        Assert.AreEqual(1,clip.channels,id);
        Assert.That(clip.length,Is.InRange(.08f,.95f),id);
    }
}
