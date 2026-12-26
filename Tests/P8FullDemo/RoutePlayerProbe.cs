#if UNITY_STANDALONE_WIN && GOLDFISH_ROUTE_TRIAL && !UNITY_EDITOR
// Only copied into a disposable diagnostic export. This component never enters a shipping build.
using System;
using System.Linq;
using UnityEngine;

public sealed class RoutePlayerProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        try
        {
            if (!Application.isBatchMode || Application.companyName != "P0Isolation" ||
                !Application.productName.StartsWith("GoldfishP8Route", StringComparison.Ordinal) ||
                !Environment.GetCommandLineArgs().Contains("-p8FullDemo") ||
                !Application.persistentDataPath.Replace('\\', '/').EndsWith("/P0Isolation/" + Application.productName,
                    StringComparison.Ordinal)) throw new InvalidOperationException("Unsafe player identity or mode.");
            YuriJourney.Begin();
            var host = new GameObject(nameof(RoutePlayerProbe));
            DontDestroyOnLoad(host);
            host.AddComponent<RoutePlayerProbe>();
            Application.targetFrameRate = 120;
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            Application.Quit(9);
        }
    }

    private void LateUpdate() => YuriJourney.Tick();
}
#endif
