using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class EntropyMusicTests
{
    [TestCase("Entropy Cinematic Intro")]
    public void SoundtrackIsIncluded(string resource)
    {
        AudioClip clip = Resources.Load<AudioClip>(resource);
        Assert.IsNotNull(clip);
        Assert.Greater(clip.length, 0f);
    }

    [TestCase("Boundary/DysonDuel")]
    [TestCase("Boundary/RiftRingsDuel")]
    public void PreviewMusicFitsDuel(string resource)
    {
        var clip = Resources.Load<AudioClip>(resource);
        Assert.IsNotNull(clip);
        Assert.AreEqual(4f, clip.length, .01f);
    }

    [UnityTest]
    public IEnumerator BootOpensHomeMenuWithMusic()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires a graphical client.");
        EditorSceneManager.OpenScene("Assets/Game/Scenes/Boot.unity");
        yield return new EnterPlayMode();

        float deadline = Time.realtimeSinceStartup + 10f;
        while ((SceneManager.GetActiveScene().name != "Menu" || !GameManager.I ||
                GameManager.I.State != GameManager.GameState.Menu) &&
               Time.realtimeSinceStartup < deadline)
            yield return null;

        Assert.AreEqual("Menu", SceneManager.GetActiveScene().name);
        Assert.AreEqual(GameManager.GameState.Menu, GameManager.I.State);
        Assert.IsNull(Object.FindFirstObjectByType<UnityEngine.Video.VideoPlayer>());
        Assert.IsNull(Resources.Load<UnityEngine.Video.VideoClip>("EntropyOpening"));
        var music = Object.FindFirstObjectByType<EntropyMusic>();
        Assert.IsNotNull(music);
        var source = music.GetComponent<AudioSource>();
        Assert.AreSame(Resources.Load<AudioClip>("Entropy Cinematic Intro"), source.clip);
        Assert.IsTrue(source.isPlaying);
        Assert.AreEqual(SettingsMenu.GetSavedVolume() / 100f, source.volume, .01f);
        yield return new ExitPlayMode();
    }

    [UnityTest]
    public IEnumerator OpeningTrackStopsInGameAndLoopsAgainInMenu()
    {
        if (Application.isBatchMode) Assert.Ignore("Requires a graphical client with audio playback.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        var music = Object.FindFirstObjectByType<EntropyMusic>();
        Assert.IsNotNull(music);
        AudioSource source = music.GetComponent<AudioSource>();
        AudioClip opening = Resources.Load<AudioClip>("Entropy Cinematic Intro");
        source.time = 1f;
        Scene menu = SceneManager.CreateScene("Menu");
        SceneManager.SetActiveScene(menu);
        yield return null;
        Assert.Greater(source.time, .5f);
        SceneManager.SetActiveScene(SceneManager.CreateScene("Game"));
        yield return null;
        Assert.IsFalse(source.isPlaying);
        SceneManager.SetActiveScene(menu);
        yield return null;
        Assert.AreSame(opening, source.clip);
        Assert.IsTrue(source.isPlaying);
        Assert.IsTrue(source.loop);
        source.time = opening.length - .2f;
        yield return new WaitForSecondsRealtime(.6f);
        Assert.IsTrue(source.isPlaying);
        Assert.Less(source.time, 2f);
        yield return new ExitPlayMode();
    }
}
