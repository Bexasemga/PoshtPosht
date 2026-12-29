using Posht.Core;
using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools.Setup
{
    /// <summary>
    /// Применяет настройки проекта кодом (воспроизводимо): слои, физика (раздел 10), имя продукта.
    /// Меню: Tools/Posht/Setup/Apply Project Settings.
    /// </summary>
    public static class ProjectSetup
    {
        public const float FixedTimestep = 1f / 60f;
        public const int SolverIterations = 10;
        public const int SolverVelocityIterations = 3;

        [MenuItem("Tools/Posht/Setup/Apply Project Settings")]
        public static void Apply()
        {
            SetupLayers();
            SetupPhysics();
            SetupAudio();
            PlayerSettings.companyName = "Posht";
            PlayerSettings.productName = "POSHT-POSHT! Chorsu";
            AssetDatabase.SaveAssets();
            Debug.Log("[ProjectSetup] Layers, physics and player settings applied.");
        }

        static void SetupLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            foreach (var (index, name) in ProjectLayers.All)
            {
                var p = layers.GetArrayElementAtIndex(index);
                if (!string.IsNullOrEmpty(p.stringValue) && p.stringValue != name)
                    Debug.LogWarning($"[ProjectSetup] Layer {index} '{p.stringValue}' overwritten with '{name}'.");
                p.stringValue = name;
            }
            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Звук: 64 живых голоса (остальные ждут виртуально, играют самые громкие) и короткий буфер — удар слышен вместе с картинкой (≈11 мс на блок).</summary>
        public static void SetupAudio()
        {
            var am = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset")[0]);
            am.FindProperty("m_DSPBufferSize").intValue = 512;
            am.FindProperty("m_RequestedDSPBufferSize").intValue = 512;
            am.FindProperty("m_RealVoiceCount").intValue = 64;
            am.FindProperty("m_VirtualVoiceCount").intValue = 512;
            am.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        static void SetupPhysics()
        {
            // Time.fixedDeltaTime вне Play Mode не сохраняется в проект — пишем ассет напрямую.
            var tmAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TimeManager.asset")[0];
            var timeManager = new SerializedObject(tmAsset);
            // В Unity 6.x шаг хранится рационально: m_Count / (m_Rate.m_Numerator / m_Rate.m_Denominator).
            var step = timeManager.FindProperty("Fixed Timestep");
            if (step.propertyType == SerializedPropertyType.Float)
                step.floatValue = FixedTimestep;
            else
            {
                long num = step.FindPropertyRelative("m_Rate.m_Numerator").longValue;
                long den = step.FindPropertyRelative("m_Rate.m_Denominator").longValue;
                step.FindPropertyRelative("m_Count").longValue = (long)System.Math.Round(FixedTimestep * num / den);
            }
            timeManager.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(tmAsset);
            Physics.defaultSolverIterations = SolverIterations;
            Physics.defaultSolverVelocityIterations = SolverVelocityIterations;

            // Матрица столкновений: триггеры не сталкиваются со статикой и друг с другом.
            Physics.IgnoreLayerCollision(ProjectLayers.Triggers, ProjectLayers.Triggers, true);
            Physics.IgnoreLayerCollision(ProjectLayers.Triggers, ProjectLayers.Environment, true);
            // NPC не на физике (NavMeshAgent) — со статикой им сталкиваться незачем.
            Physics.IgnoreLayerCollision(ProjectLayers.NPC, ProjectLayers.Environment, true);
            Physics.IgnoreLayerCollision(ProjectLayers.NPC, ProjectLayers.NPC, true);
            // NPC ↔ Cargo — решим на M2/M4 (пока включено).
        }
    }
}
