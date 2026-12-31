using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class MenuResultTests
{
    [Test]
    public void ShotFeedbackIgnoresDelayedCarriesLiveBouncesAndStaleSnapshots()
    {
        var shot = new StarShotFeedback();
        var stars = new StarMatchState {active=true,carrier=1};
        shot.Released(1,stars,0);
        Assert.IsNull(shot.Observe(stars,.2,false));
        stars.carrier=0;
        Assert.IsNull(shot.Observe(stars,.25,false));
        Assert.IsNull(shot.Observe(stars,.5,false));
        stars.carrier=-2;
        StringAssert.Contains("Opponent",shot.Observe(stars,.75,false));
        Assert.IsNull(shot.Observe(stars,.8,false));
        stars.carrier=0;
        shot.Released(1,stars,1);
        stars.bubble=true;
        StringAssert.Contains("reset",shot.Observe(stars,1.5,false));
        stars.bubble=false;
        shot.Released(1,stars,2);
        stars.cyanScore=1;
        stars.bubble=true;
        Assert.IsNull(shot.Observe(stars,2.1,false));
        stars.bubble=false;
        shot.Released(-1,stars,3);
        stars.carrier=1;
        Assert.IsNull(shot.Observe(stars,18,false));
        shot.Released(-1,stars,19);
        Assert.IsNull(shot.Observe(stars,19.1,true));
    }

    [Test]
    public void HighlightRequiresContinuousPossessionAndRealContact()
    {
        var play = new DecisivePlay();
        play.Catch(1);
        play.Release(1);
        play.Impact();
        StringAssert.Contains("banked", play.Dyson(1, 1));
        play.Catch(2);
        play.Release(2);
        StringAssert.Contains("teammate", play.Dyson(1, 1));
        play.Catch(-2);
        play.Release(-2);
        StringAssert.DoesNotContain("teammate", play.Dyson(-1, 1));
        play.Deflect(1, true);
        StringAssert.Contains("Slice", play.Dyson(1, 1));
        play.Deflect(-2, false);
        StringAssert.DoesNotContain("Slice", play.Dyson(-1, 1));
        play.Catch(-2);
        play.Release(-2);
        StringAssert.DoesNotContain("teammate", play.Dyson(-1, 1));
    }

    [Test]
    public void HighlightDistinguishesATieFromAStoppedRiftClock()
    {
        var play = new DecisivePlay();
        var round = new RiftRound();
        round.Add(1,9);
        round.Add(-1,9);
        round.Resolve(10);
        play.Clock(0, round);
        StringAssert.Contains("full 20-second",play.Rift(1));
        round.Add(1,1);
        round.Resolve(11);
        int leader = round.leader;
        round.Add(-1,1);
        round.Resolve(12);
        play.Clock(leader,round);
        StringAssert.Contains("Orange tied at 10",play.Rift(-1));
        StringAssert.Contains("Cyan rebuilt",play.Rift(1));
    }

    [TestCase("Lost", "Your final Soul Bar broke.", "You lost!", "Your final Soul Bar broke.")]
    [TestCase("Won", "The CPU fell into the black hole.", "You won!", "The CPU fell into the black hole.")]
    [TestCase("Won", "Dyson ignition (Cyan 2, Orange 1)", "You won!", "Me: 2\nRival: 1")]
    [TestCase("Lost", "Dyson ignition (Cyan 1, Orange 2)", "You lost!", "Me: 1\nRival: 2")]
    public void AuthoredCardKeepsTheCauseWhileRematchStatusChanges(string panelName, string cause, string generic, string expectedDetail)
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Game/Scenes/Menu.unity");
        try
        {
            var controller = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MenuUIController>(true)).Single();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var show = typeof(MenuUIController).GetMethod(panelName == "Won" ? "ShowWin" : "ShowLose", flags);
            var status = typeof(MenuUIController).GetMethod("ShowRematchStatus", flags);
            show.Invoke(controller, new object[] { cause });
            var reference = new SerializedObject(controller).FindProperty(panelName == "Won" ? "winPanel" : "losePanel");
            Transform panel = ((GameObject)reference.objectReferenceValue).transform;
            Assert.IsTrue(panel.gameObject.activeSelf);
            Transform card = panel.Find("ResultCard");
            var reason = card.Find("ResultReason").GetComponent<TMP_Text>();
            var rematch = card.Find("RematchStatus").GetComponent<TMP_Text>();
            Assert.AreEqual(expectedDetail, reason.text);
            Assert.IsTrue(reason.gameObject.activeInHierarchy);
            Assert.IsFalse(reason.raycastTarget || rematch.raycastTarget);
            Assert.That(reason.rectTransform.anchoredPosition.y - reason.rectTransform.rect.height / 2,
                Is.GreaterThan(rematch.rectTransform.anchoredPosition.y + rematch.rectTransform.rect.height / 2));
            foreach (var button in panel.GetComponentsInChildren<Button>(true))
            {
                var rect = (RectTransform)button.transform;
                Assert.That(rematch.rectTransform.anchoredPosition.y - rematch.rectTransform.rect.height / 2,
                    Is.GreaterThan(rect.anchoredPosition.y + rect.rect.height / 2));
            }
            status.Invoke(controller, new object[] { "Waiting for the other player..." });
            Assert.AreEqual("Waiting for the other player...", rematch.text);
            Assert.IsTrue(rematch.gameObject.activeSelf);
            Assert.AreEqual(expectedDetail, reason.text);
            status.Invoke(controller, new object[] { "" });
            Assert.IsFalse(rematch.gameObject.activeSelf);
            show.Invoke(controller, new object[] { generic });
            Assert.IsFalse(reason.gameObject.activeSelf);
            show.Invoke(controller, new object[] { cause });
            Assert.AreSame(reason, card.Find("ResultReason").GetComponent<TMP_Text>());
            Assert.IsTrue(reason.gameObject.activeSelf);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [TestCase("You fell into the black hole.", "The CPU fell into the black hole.")]
    [TestCase("Your final Soul Bar broke.", "The CPU lost its final Soul Bar.")]
    [TestCase("You went out of bounds.", "The CPU went out of bounds.")]
    public void CpuPracticeWinReportsTheVictimsCauseFromTheWinnersPerspective(string reason, string summary)
    {
        Assert.AreEqual(summary, BoundaryPlayerState.CpuDefeatReason(reason));
    }
}
