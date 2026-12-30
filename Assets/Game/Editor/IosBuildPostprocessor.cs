using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
using UnityEngine;

public static class IosBuildPostprocessor
{
    private const string MarketingVersion = "1.17";
    private const string BuildNumber = "41";

    [PostProcessBuild(999)]
    private static void ConfigureIosVersion(BuildTarget target, string buildPath)
    {
        if (target != BuildTarget.iOS)
            return;

        string infoPlistPath = Path.Combine(buildPath, "Info.plist");
        PlistDocument infoPlist = new PlistDocument();
        infoPlist.ReadFromFile(infoPlistPath);
        infoPlist.root.SetString("CFBundleShortVersionString", MarketingVersion);
        infoPlist.root.SetString("CFBundleVersion", BuildNumber);
        var google = new PlistDocument();
        google.ReadFromFile("Assets/Game/Backend/GoogleService-Info.plist");
        if (google.root.values.TryGetValue("CLIENT_ID", out var client) &&
            google.root.values.TryGetValue("REVERSED_CLIENT_ID", out var scheme))
        {
            infoPlist.root.SetString("GIDClientID", client.AsString());
            var urls = infoPlist.root.values.TryGetValue("CFBundleURLTypes", out var types)
                ? types.AsArray() : infoPlist.root.CreateArray("CFBundleURLTypes");
            urls.AddDict().CreateArray("CFBundleURLSchemes").AddString(scheme.AsString());
        }
        else
        {
            Debug.Log(
                "Enable Google sign-in and refresh GoogleService-Info.plist for com.alvin.entropy before releasing accounts. Google sign-in will be unavailable in this export.");
        }
        infoPlist.WriteToFile(infoPlistPath);

        string projectPath = PBXProject.GetPBXProjectPath(buildPath);
        PBXProject project = new PBXProject();
        project.ReadFromFile(projectPath);
        string mainTargetGuid = project.GetUnityMainTargetGuid();
        project.SetBuildProperty(mainTargetGuid, "MARKETING_VERSION", MarketingVersion);
        project.SetBuildProperty(mainTargetGuid, "CURRENT_PROJECT_VERSION", BuildNumber);
        string framework = project.GetUnityFrameworkTargetGuid();
        string package = project.AddRemotePackageReferenceAtVersion(
            "https://github.com/google/GoogleSignIn-iOS.git", "9.2.0");
        project.AddRemotePackageFrameworkToProject(framework, "GoogleSignIn", package, false);
        const string source = "PlayerAccount.swift";
        File.Copy("Assets/Game/Editor/Accounts/PlayerAccount.swift.txt", Path.Combine(buildPath, source), true);
        project.AddFileToBuild(framework, project.AddFile(source, source, PBXSourceTree.Source));
        // Native account artwork must be available in the app bundle before the menu loads.
        foreach (string artwork in new[] { "MenuSingularity.png", "AccountGoogle.png" })
        {
            File.Copy("Assets/Game/Editor/Accounts/" + artwork, Path.Combine(buildPath, artwork), true);
            project.AddFileToBuild(mainTargetGuid, project.AddFile(artwork, artwork, PBXSourceTree.Source));
        }
        project.SetBuildProperty(framework, "SWIFT_VERSION", "5.0");
        project.SetBuildProperty(mainTargetGuid, "ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES", "YES");

        string entitlementFile = project.GetBuildPropertyForAnyConfig(mainTargetGuid, "CODE_SIGN_ENTITLEMENTS");
        if (string.IsNullOrEmpty(entitlementFile)) entitlementFile = "Entropy.entitlements";
        string entitlementPath = Path.Combine(buildPath, entitlementFile);
        var entitlements = new PlistDocument();
        if (File.Exists(entitlementPath)) entitlements.ReadFromFile(entitlementPath);
        entitlements.root.CreateArray("com.apple.developer.applesignin").AddString("Default");
        entitlements.root.SetBoolean("com.apple.developer.declared-age-range", true);
        entitlements.WriteToFile(entitlementPath);
        project.SetBuildProperty(mainTargetGuid, "CODE_SIGN_ENTITLEMENTS", entitlementFile);
        // UnityFramework links the Swift packages, but the app target ships their resource bundles.
        project.AddShellScriptBuildPhase(mainTargetGuid, "Include SDK privacy bundles", "/bin/bash",
            @"set -eu
resources=""$TARGET_BUILD_DIR/$UNLOCALIZED_RESOURCES_FOLDER_PATH""
for bundle in ""$BUILT_PRODUCTS_DIR""/{AppAuth,Firebase,GTMAppAuth,GTMSessionFetcher,GoogleSignIn,GoogleUtilities,Promises,abseil,gRPC,leveldb,nanopb}_*.bundle; do
    [ -d ""$bundle"" ] || continue
    /usr/bin/plutil -lint ""$bundle/PrivacyInfo.xcprivacy""
    /usr/bin/ditto ""$bundle"" ""$resources/$(basename ""$bundle"")""
done
for required in Firebase_FirebaseAuth Firebase_FirebaseCore Firebase_FirebaseFirestore GoogleSignIn_GoogleSignIn; do
    if [ ! -f ""$resources/$required.bundle/PrivacyInfo.xcprivacy"" ]; then
        echo ""error: Missing $required privacy manifest""
        exit 1
    fi
done
");
        project.WriteToFile(projectPath);

        Debug.Log($"iOS version enforced: {MarketingVersion} ({BuildNumber}) in {buildPath}");
    }
}
