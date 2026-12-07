using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Posht.EditorTools.Setup
{
    /// <summary>
    /// Устанавливает пакеты проекта через Package Manager API (версии выбирает Unity — совместимые с редактором).
    /// Меню: Tools/Posht/Setup/Install Packages. В batchmode: -executeMethod Posht.EditorTools.Setup.PackageSetup.InstallBatch
    /// </summary>
    public static class PackageSetup
    {
        public static readonly string[] Required =
        {
            "com.unity.cinemachine",
            "com.unity.probuilder",
            "com.unity.ai.navigation",
            "com.unity.localization",
            "com.unity.test-framework",
        };

        public static readonly string[] Removed =
        {
            "com.unity.collab-proxy", // Unity Version Control — используем git
        };

        static AddAndRemoveRequest _request;
        static bool _exitWhenDone;

        [MenuItem("Tools/Posht/Setup/Install Packages")]
        public static void Install() => Start(false);

        public static void InstallBatch() => Start(true);

        static void Start(bool exit)
        {
            _exitWhenDone = exit;
            _request = Client.AddAndRemove(Required, Removed);
            EditorApplication.update += Poll;
            Debug.Log("[PackageSetup] Installing: " + string.Join(", ", Required));
        }

        static void Poll()
        {
            if (!_request.IsCompleted) return;
            EditorApplication.update -= Poll;
            int code = 0;
            if (_request.Status == StatusCode.Success)
            {
                Debug.Log("[PackageSetup] OK: " + string.Join(", ",
                    _request.Result.Select(p => p.name + "@" + p.version)
                        .Where(s => Required.Any(r => s.StartsWith(r + "@")))));
            }
            else
            {
                Debug.LogError("[PackageSetup] FAILED: " + _request.Error?.message);
                code = 1;
            }
            if (_exitWhenDone) EditorApplication.Exit(code);
        }
    }
}
