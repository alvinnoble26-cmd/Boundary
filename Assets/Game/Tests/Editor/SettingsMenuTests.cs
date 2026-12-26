using NUnit.Framework;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class SettingsMenuTests
{
    [TestCase(true)]
    [TestCase(false)]
    public void BackOrTimeoutDisarmsDesktopAccountDeletion(bool closePanel)
    {
        var root = new GameObject("Options test", typeof(RectTransform));
        try
        {
            var ui = root.AddComponent<OtherInformationUI>();
            var panel = new GameObject("Account", typeof(RectTransform));
            panel.transform.SetParent(root.transform, false);
            var label = panel.AddComponent<TextMeshProUGUI>();
            label.text = "TAP AGAIN TO DELETE";
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(OtherInformationUI);
            type.GetField("optionsMenu", flags).SetValue(ui, root);
            type.GetField("optionsButton", flags).SetValue(ui, root.AddComponent<Button>());
            type.GetField("informationPanel", flags).SetValue(ui, panel);
            type.GetField("deleteAccountText", flags).SetValue(ui, label);
            var deadline = type.GetField("deleteConfirmationExpiresAt", flags);
            deadline.SetValue(ui, closePanel ? Time.unscaledTime + 6f : 0.01f);
            type.GetMethod(closePanel ? "Close" : "Update", flags).Invoke(ui, null);
            Assert.AreEqual(0f, deadline.GetValue(ui));
            Assert.AreEqual("DELETE ACCOUNT", label.text);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void VolumePercentConvertsToMixerDecibels()
    {
        Assert.AreEqual(-80f, SettingsMenu.VolumePercentToDecibels(0f), 0.001f);
        Assert.AreEqual(-6.0206f, SettingsMenu.VolumePercentToDecibels(50f), 0.001f);
        Assert.AreEqual(0f, SettingsMenu.VolumePercentToDecibels(100f), 0.001f);
    }

    [Test]
    public void ScreenFlashesHasItsOwnDefaultOnPreference()
    {
        Assert.AreNotEqual(SettingsMenu.ScreenShakePreferenceKey, SettingsMenu.ScreenFlashesPreferenceKey);
        Assert.IsTrue(SettingsMenu.IsPreferenceOn(1));
        Assert.IsFalse(SettingsMenu.IsPreferenceOn(0));
        Assert.IsFalse(SettingsMenu.ScreenFlashesLabel.Contains("SHAKE"),
            "the layout finds the shake row by the word SHAKE");
    }

    [Test]
    public void VolumePercentIsClampedToSupportedRange()
    {
        Assert.AreEqual(-80f, SettingsMenu.VolumePercentToDecibels(-1f), 0.001f);
        Assert.AreEqual(0f, SettingsMenu.VolumePercentToDecibels(101f), 0.001f);
    }
}
