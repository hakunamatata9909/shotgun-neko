using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    // In an unfocused batch editor the input system normally routes a virtual keyboard's
    // events to editor controls only. Use the same Game-view routing as InputTestFixture.
    // Only the temporary, in-memory settings used by our play checks are touched.
    static class BatchGameInput
    {
        [InitializeOnLoadMethod]
        static void Register()
        {
            if (!Application.isBatchMode || !Array.Exists(Environment.GetCommandLineArgs(),
                    arg => arg.StartsWith("ShotgunNeko.", StringComparison.Ordinal))) return;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode) return;
                var settings = Object.Instantiate(InputSystem.settings);
                settings.hideFlags = HideFlags.HideAndDontSave;
                settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings = settings;
            };
        }
    }
}
