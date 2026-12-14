using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

[InitializeOnLoad]
internal static class CodexApkEditorJob20261210
{
    private const string Output = @"C:\Users\Muneeb Nazir\Documents\Codex\2026-12-09\whe\outputs\ArrowSort-MobileFix-20261210-112440.apk";
    private const string Status = @"C:\Users\Muneeb Nazir\Documents\Codex\2026-12-09\whe\work\android-apk\ArrowSort-MobileFix-20261210-112440.status";
    private const string Trigger = @"C:\Users\Muneeb Nazir\Documents\Codex\2026-12-09\whe\work\android-apk\ArrowSort-MobileFix-20261210-112440.start";

    static CodexApkEditorJob20261210()
    {
        EditorApplication.update += RunWhenIdle;
    }

    private static void RunWhenIdle()
    {
        if (File.Exists(Status))
        {
            EditorApplication.update -= RunWhenIdle;
            return;
        }
        if (!File.Exists(Trigger) || typeof(FirebaseManager).GetMethod("InitializeAfterStartup") == null || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer)
            return;

        EditorApplication.update -= RunWhenIdle;
        File.WriteAllText(Status, "STARTED" + Environment.NewLine);
        Application.logMessageReceived += CaptureBuildError;
        try
        {
            CodexApkBuild20261210.BuildAt(Output);
            File.AppendAllText(Status, "SUCCEEDED" + Environment.NewLine);
        }
        catch (Exception error)
        {
            File.AppendAllText(Status, "FAILED: " + error.Message + Environment.NewLine);
            Debug.LogException(error);
        }
        finally
        {
            Application.logMessageReceived -= CaptureBuildError;
        }
    }

    private static void CaptureBuildError(string message, string stackTrace, LogType type)
    {
        if (type is LogType.Exception or LogType.Error or LogType.Assert ||
            message.StartsWith("CODEX APK", StringComparison.Ordinal))
            File.AppendAllText(Status, message + Environment.NewLine);
    }
}

