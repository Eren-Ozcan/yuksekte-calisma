using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Meta XR Core writes an access token and this computer's network address into every player, even with its agent
/// feature off (DevAgentBuildProcessor, order 1). This runs after it and blanks both, for command line and menu builds
/// alike; the package puts the editor's own values back when the build is done.
/// Tools/check_build_secrets.py checks the built files.
/// </summary>
public class LocalSecretsGuard : IPreprocessBuildWithReport
{
    const string SettingsPath = "Assets/Resources/DevAgentSettings.asset";
    static readonly string[] Fields = { "accessToken", "serverAddress" };

    public int callbackOrder => int.MaxValue;

    public void OnPreprocessBuild(BuildReport report)
    {
        var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(SettingsPath);
        if (asset == null) return;
        var settings = new SerializedObject(asset);
        foreach (var field in Fields)
        {
            var property = settings.FindProperty(field);
            if (property == null)
                throw new BuildFailedException($"DevAgentSettings has no field {field}: the Meta package changed, check what goes into the build.");
            property.stringValue = "";
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
        Debug.Log("[LocalSecretsGuard] Token and address kept out of the build.");
    }
}
