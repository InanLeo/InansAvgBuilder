#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
// Instrumented copy only. Put this file in the disposable diagnostic project's Assets root.
// Standalone batch mode has no reliable automatic successful exit for this game's menu.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-9000)]
public sealed class P8ColdLocaleProbe : MonoBehaviour
{
    private bool finished;
    private float deadline;
    private int errors;
    private string first = "unobserved";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!Application.companyName.StartsWith("P8Trace", StringComparison.Ordinal) ||
            !Application.productName.StartsWith("GoldfishTrace", StringComparison.Ordinal)) return;
        if (!Application.isBatchMode || SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            Application.Quit(9);
            return;
        }
        var root = new GameObject(nameof(P8ColdLocaleProbe));
        DontDestroyOnLoad(root);
        root.AddComponent<P8ColdLocaleProbe>();
    }

    private void Awake()
    {
        deadline = Time.realtimeSinceStartup + 30;
        Application.logMessageReceived += Observe;
    }

    private void Observe(string message, string stack, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors++;
    }

    private void Update()
    {
        if (!finished && Time.realtimeSinceStartup >= deadline) Finish(8);
    }

    private static void Mark(string message) => Debug.Log($"P8TRACE frame={Time.frameCount} {message}");

    private void Finish(int result)
    {
        if (finished) return;
        finished = true;
        Application.logMessageReceived -= Observe;
        Mark($"complete exit={result} observedErrors={errors} first={first}");
        Application.Quit(result);
    }

    private IEnumerator Start()
    {
        Mark($"scene={SceneManager.GetActiveScene().name} batch={Application.isBatchMode} " +
            $"graphics={SystemInfo.graphicsDeviceType} identity={Application.companyName}/{Application.productName}");
        if (SceneManager.GetActiveScene().name != "Main Menu") { Finish(7); yield break; }
        bool observe = Array.IndexOf(Environment.GetCommandLineArgs(), "-p8observe") >= 0;
        if (observe)
        {
            var selected = LocalizationSettings.SelectedLocale;
            var initial = LocalizationSettings.InitializationOperation;
            first = "pending";
            Mark($"selected={selected?.Identifier.Code} initial={initial.Status}");
            initial.Completed += handle =>
            {
                first = handle.Status.ToString();
                Mark($"initialCompleted={first} message={handle.OperationException?.Message}");
            };
        }

        // Passive control does not touch localization during the first four seconds.
        yield return new WaitForSecondsRealtime(4);
        var current = LocalizationSettings.InitializationOperation;
        var assets = LocalizationSettings.AssetDatabase;
        var strings = LocalizationSettings.StringDatabase;
        string code = LocalizationSettings.SelectedLocale?.Identifier.Code;
        Mark($"settled={code} active={current.Status} assets={assets.PreloadOperation.Status} strings={strings.PreloadOperation.Status}");
        bool ready = code == "zh-Hans" && current.Status == AsyncOperationStatus.Succeeded &&
            assets.PreloadOperation.Status == AsyncOperationStatus.Succeeded &&
            strings.PreloadOperation.Status == AsyncOperationStatus.Succeeded;
        var locales = LocalizationSettings.AvailableLocales.Locales;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var locale in locales)
        {
            string id = locale.Identifier.Code;
            bool raw = assets.IsTableLoaded("RawImage", locale);
            bool ui = strings.IsTableLoaded("UIStringTable", locale);
            bool dialogue = strings.IsTableLoaded("DialogueLocalTable", locale);
            Mark($"cached={id} raw={raw} ui={ui} dialogue={dialogue}");
            if (id == code) ready &= raw && ui && dialogue;
        }
        foreach (var locale in locales)
        {
            string id = locale.Identifier.Code;
            ready &= seen.Add(id);
            var raw = assets.GetTableAsync("RawImage", locale);
            yield return raw;
            Mark($"locale={id} RawImage={raw.Status} entries={raw.Result?.Count}");
            ready &= raw.Status == AsyncOperationStatus.Succeeded && raw.Result?.Count == 5;
            foreach (string table in new[] { "UIStringTable", "DialogueLocalTable" })
            {
                var request = strings.GetTableAsync(table, locale);
                yield return request;
                Mark($"locale={id} {table}={request.Status} entries={request.Result?.Count}");
                int expected = table == "UIStringTable" ? 32 : id == "en" ? 527 : 529;
                ready &= request.Status == AsyncOperationStatus.Succeeded && request.Result?.Count == expected;
            }
        }
        ready &= seen.SetEquals(new[] { "zh-Hans", "en" });
        // Exit 0 describes the settled tables only. The first handle and error log remain separate.
        Finish(ready ? 0 : 6);
    }
}
#endif
