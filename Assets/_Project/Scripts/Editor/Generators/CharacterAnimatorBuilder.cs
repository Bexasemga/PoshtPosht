using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Этап 4: общий Animator Controller персонажей (герой и NPC — Humanoid, поэтому один контроллер на всех).
    /// Параметры:
    ///   Speed (float, м/с)  — дерево Idle(0) / Walk(1.4) / Run(3.6);
    ///   Pushing, Carrying (bool) — ходьба с тачкой / с ящиком, скорость клипа следует за Speed;
    ///   Talking, Selling (bool) — продавцы и покупатели на месте;
    ///   LookAround, PickUp (trigger) — разовые действия, затем возврат в движение.
    /// Перезапускаемый: контроллер пересоздаётся по тому же пути (GUID сохраняется — ассет не удаляется).
    /// </summary>
    public static class CharacterAnimatorBuilder
    {
        public const string ControllerPath = "Assets/_Project/Art/Animation/AC_Character.controller";
        const string AnimsFolder = "Assets/_Project/Art/Models/Characters/Anims";

        public const float WalkSpeed = 1.4f;
        public const float RunSpeed = 3.6f;

        public static readonly string[] ClipNames =
            { "Idle", "Walk", "Run", "PushCart", "LookAround", "Talk", "PickUp", "Sell", "CarryBox", "Sweep", "Pour", "Arrange",
              "WalkOld", "WalkSoft", "Greet", "Haggle", "Refuse", "Dance", "Sit", "Tea", "SitBench", "Phone" };

        public static AnimationClip LoadClip(string name) =>
            AssetDatabase.LoadAllAssetsAtPath($"{AnimsFolder}/A_{name}.fbx")
                .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));

        /// <summary>В git лежит старая копия контроллера (файл не коммитим): в сборке из чистого клона люди не садятся и не
        /// танцуют. Перед сборкой игры проверяем параметры и при нужде собираем контроллер заново.</summary>
        public static void EnsureFresh()
        {
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var have = ac ? ac.parameters.Select(p => p.name).ToArray() : System.Array.Empty<string>();
            if (new[] { "Sitting", "SitBench", "Dancing", "Haggling", "Tea", "Phoning", "Greet", "Refuse", "Style" }.All(have.Contains)) return;
            Debug.LogWarning("[Animator] контроллер в проекте старый — собираю заново");
            Build();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/Posht/Art/Build Character Animator")]
        public static AnimatorController Build()
        {
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var n in ClipNames)
            {
                var c = LoadClip(n);
                if (c == null) { Debug.LogError($"[Animator] нет клипа A_{n}.fbx — запустите export_assets.py -- anims"); return null; }
                clips[n] = c;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ControllerPath)!);
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ac == null) ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            Reset(ac);

            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Pushing", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Carrying", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Talking", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Selling", AnimatorControllerParameterType.Bool);
            // кат-сцены трейлера: дворник метёт, продавец поливает перед прилавком, раскладывает товар
            ac.AddParameter("Sweeping", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Pouring", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Arranging", AnimatorControllerParameterType.Bool);
            // v4: торг, праздник, отдых на тапчане/скамейке, телефон; Style — походка (0 обычная, 1 старческая, 2 мягкая)
            foreach (var b in new[] { "Haggling", "Dancing", "Sitting", "Tea", "SitBench", "Phoning" }) ac.AddParameter(b, AnimatorControllerParameterType.Bool);
            ac.AddParameter("Style", AnimatorControllerParameterType.Float);
            ac.AddParameter("Greet", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Refuse", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("LookAround", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("PickUp", AnimatorControllerParameterType.Trigger);

            var sm = ac.layers[0].stateMachine;

            // движение: дерево по скорости
            var loco = sm.AddState("Locomotion", new Vector3(300, 0));
            var tree = new BlendTree { name = "Locomotion", blendType = BlendTreeType.Simple1D, blendParameter = "Speed", useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(tree, ac);
            tree.AddChild(clips["Idle"], 0f);
            var gait = new BlendTree { name = "Gait", blendType = BlendTreeType.Simple1D, blendParameter = "Style", useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(gait, ac);
            gait.AddChild(clips["Walk"], 0f);
            gait.AddChild(clips["WalkOld"], 1f);
            gait.AddChild(clips["WalkSoft"], 2f);
            tree.AddChild(gait, WalkSpeed);
            tree.AddChild(clips["Run"], RunSpeed);
            loco.motion = tree;
            sm.defaultState = loco;

            // ходьба с тачкой / с ящиком: темп клипа = Speed / скорость шага
            // с тачкой стоя — Idle (кисти держит IK на ручках), иначе стоя замирали в позе шага
            var push = sm.AddState("PushCart", new Vector3(600, -120));
            var pushTree = new BlendTree { name = "PushCart", blendType = BlendTreeType.Simple1D, blendParameter = "Speed", useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(pushTree, ac);
            pushTree.AddChild(clips["Idle"], 0f);
            pushTree.AddChild(clips["PushCart"], 0.35f);
            pushTree.AddChild(clips["PushCart"], RunSpeed);
            var kids = pushTree.children;
            kids[1].timeScale = 0.35f / WalkSpeed;  // медленный шаг — медленный клип
            kids[2].timeScale = RunSpeed / WalkSpeed; // темп шагов растёт со скоростью
            pushTree.children = kids;
            push.motion = pushTree;
            var carry = Moving(sm, "CarryBox", clips["CarryBox"], new Vector3(600, 120));
            var talk = sm.AddState("Talk", new Vector3(0, -120)); talk.motion = clips["Talk"];
            var sell = sm.AddState("Sell", new Vector3(0, 120)); sell.motion = clips["Sell"];
            var look = sm.AddState("LookAround", new Vector3(300, -240)); look.motion = clips["LookAround"];
            var pick = sm.AddState("PickUp", new Vector3(300, 240)); pick.motion = clips["PickUp"];

            BoolPair(loco, push, "Pushing");
            BoolPair(loco, carry, "Carrying");
            BoolPair(loco, talk, "Talking");
            BoolPair(loco, sell, "Selling");
            foreach (var (clip, flag, y) in new[] { ("Sweep", "Sweeping", 360), ("Pour", "Pouring", 480), ("Arrange", "Arranging", 600),
                         ("Haggle", "Haggling", 720), ("Dance", "Dancing", 840), ("Sit", "Sitting", 960), ("SitBench", "SitBench", 1080), ("Phone", "Phoning", 1200) })
            {
                var st = sm.AddState(clip, new Vector3(0, y)); st.motion = clips[clip];
                BoolPair(loco, st, flag);
                if (clip == "Sit")                                    // чаепитие — поверх сидения: пиала ко рту и обратно
                {
                    var tea = sm.AddState("Tea", new Vector3(-300, y)); tea.motion = clips["Tea"];
                    BoolPair(st, tea, "Tea");
                }
            }

            // разовые: из любого состояния, назад в движение по окончании
            var greet = sm.AddState("Greet", new Vector3(600, -240)); greet.motion = clips["Greet"];
            var refuse = sm.AddState("Refuse", new Vector3(600, 240)); refuse.motion = clips["Refuse"];
            foreach (var (st, trig) in new[] { (look, "LookAround"), (pick, "PickUp"), (greet, "Greet"), (refuse, "Refuse") })
            {
                var t = sm.AddAnyStateTransition(st);
                t.AddCondition(AnimatorConditionMode.If, 0, trig);
                t.duration = 0.15f; t.canTransitionToSelf = false;
                var back = st.AddTransition(loco);
                back.hasExitTime = true; back.exitTime = st == look ? 1f : 0.92f; back.duration = 0.2f;
            }

            // IK-проход: руки на ручках тачки (CharacterAnimatorDriver.OnAnimatorIK)
            var layers = ac.layers;
            layers[0].iKPass = true;
            ac.layers = layers;

            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Animator] {ControllerPath}: {sm.states.Length} состояний, {ac.parameters.Length} параметров");
            return ac;
        }

        static AnimatorState Moving(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos)
        {
            var st = sm.AddState(name, pos);
            st.motion = clip;
            st.speedParameterActive = true;
            st.speedParameter = "Speed";
            st.speed = 1f / WalkSpeed; // при Speed = 1.4 м/с клип идёт в родном темпе; стоим — поза замирает
            return st;
        }

        static void BoolPair(AnimatorState from, AnimatorState to, string param)
        {
            var on = from.AddTransition(to);
            on.AddCondition(AnimatorConditionMode.If, 0, param);
            on.hasExitTime = false; on.duration = 0.2f;
            var off = to.AddTransition(from);
            off.AddCondition(AnimatorConditionMode.IfNot, 0, param);
            off.hasExitTime = false; off.duration = 0.2f;
        }

        /// <summary>Очистить контроллер, не удаляя ассет (ссылки и GUID остаются).</summary>
        static void Reset(AnimatorController ac)
        {
            foreach (var p in ac.parameters.ToArray()) ac.RemoveParameter(p);
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>().ToArray())
                Object.DestroyImmediate(sub, true);
            var sm = ac.layers[0].stateMachine;
            foreach (var t in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(t);
            foreach (var s in sm.states.ToArray()) sm.RemoveState(s.state);
        }
    }
}
