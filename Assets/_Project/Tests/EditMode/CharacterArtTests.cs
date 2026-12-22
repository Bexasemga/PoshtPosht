using System.Linq;
using NUnit.Framework;
using Posht.EditorTools.Art;
using Posht.EditorTools.Generators;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Posht.Tests
{
    /// <summary>Этап 4: персонажи (Humanoid) и общий Animator Controller.</summary>
    public class CharacterArtTests
    {
        [Test]
        public void AllRosterCharacters_HaveValidHumanoidAvatar()
        {
            foreach (var n in CharacterArtCheck.Roster)
            {
                var path = $"Assets/_Project/Art/Models/Characters/SK_{n}.fbx";
                var av = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
                Assert.IsNotNull(av, $"нет аватара у {n}");
                Assert.IsTrue(av.isValid && av.isHuman, $"{n}: аватар не Humanoid");
            }
        }

        [Test]
        public void AllClips_ImportedAsHumanoid_WithExpectedLooping()
        {
            foreach (var c in CharacterAnimatorBuilder.ClipNames)
            {
                var clip = CharacterAnimatorBuilder.LoadClip(c);
                Assert.IsNotNull(clip, $"нет клипа {c}");
                Assert.IsTrue(clip.isHumanMotion, $"{c} не Humanoid");
                Assert.AreEqual(c is not ("PickUp" or "Greet" or "Refuse"), clip.isLooping, $"{c}: зацикливание");
            }
        }

        [Test]
        public void Controller_HasParametersAndStates()
        {
            var ac = CharacterAnimatorBuilder.Build();
            Assert.IsNotNull(ac);
            var p = ac.parameters.Select(x => x.name).ToArray();
            CollectionAssert.IsSubsetOf(new[] { "Speed", "Pushing", "Carrying", "Talking", "Selling", "LookAround", "PickUp" }, p);
            var states = ac.layers[0].stateMachine.states.Select(s => s.state.name).ToArray();
            CollectionAssert.IsSubsetOf(new[] { "Locomotion", "PushCart", "CarryBox", "Talk", "Sell", "LookAround", "PickUp" }, states);
            Assert.AreEqual("Locomotion", ac.layers[0].stateMachine.defaultState.name);
            var tree = (BlendTree)ac.layers[0].stateMachine.defaultState.motion;
            Assert.AreEqual(3, tree.children.Length);
            // повторная сборка не плодит дубликаты
            CharacterAnimatorBuilder.Build();
            Assert.AreEqual(18, ac.layers[0].stateMachine.states.Length);
            Assert.AreEqual(3, AssetDatabase.LoadAllAssetsAtPath(CharacterAnimatorBuilder.ControllerPath).OfType<BlendTree>().Count()); // Locomotion + Gait + PushCart; перезапуск сборщика не плодит дубли
        }
    }
}
