using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class CodexApkBuild20261210
{
    public static void Run()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int outputArgument = Array.IndexOf(arguments, "-codexApkOutput");
        if (outputArgument < 0 || outputArgument + 1 >= arguments.Length)
            throw new BuildFailedException("APK output path is required.");
        BuildAt(Path.GetFullPath(arguments[outputArgument + 1]));
    }

    internal static void BuildAt(string output)
    {
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        if (scenes.Length == 0) throw new BuildFailedException("No Android scenes are enabled.");
        Directory.CreateDirectory(Path.GetDirectoryName(output));

        bool customSigning = PlayerSettings.Android.useCustomKeystore;
        bool savedBundleMode = EditorUserBuildSettings.buildAppBundle;
        try
        {
            if (customSigning && (string.IsNullOrEmpty(PlayerSettings.Android.keystorePass) ||
                                  string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass)))
            {
                PlayerSettings.Android.useCustomKeystore = false;
                Debug.Log("CODEX APK signing: Android debug key because the custom keystore passwords are not present.");
            }
            else
                Debug.Log("CODEX APK signing: " + (customSigning ? "project keystore" : "Android debug key"));

            EditorUserBuildSettings.buildAppBundle = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            Debug.Log($"CODEX APK result: {report.summary.result}. Errors: {report.summary.totalErrors}. Bytes: {report.summary.totalSize}.");
            if (report.summary.result != BuildResult.Succeeded || !File.Exists(output))
                throw new BuildFailedException("APK build did not produce an artifact.");
        }
        finally
        {
            EditorUserBuildSettings.buildAppBundle = savedBundleMode;
            PlayerSettings.Android.useCustomKeystore = customSigning;
        }
    }
}
