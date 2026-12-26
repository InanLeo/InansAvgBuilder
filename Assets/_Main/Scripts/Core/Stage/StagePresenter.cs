#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using CHARACTERS;
using DG.Tweening;
using DIALOGUE;
using UnityEngine;
using UnityEngine.UI;

namespace VISUALNOVEL
{
    // One instance per dedicated, initially empty scene. No input, history or progress callbacks.
    internal sealed class StagePresenter
    {
        internal sealed class Operation
        {
            internal readonly StageState Target;
            internal readonly List<Tween> Fades = new List<Tween>();
            internal Coroutine Reveal;

            internal Operation(StageState target) => Target = target;
        }

        private sealed class Pose
        {
            internal StageActor Target;
            internal RectTransform Prefab;
            internal Sprite[] Sprites;
        }

        private readonly object session;
        private readonly DialogueSystem dialogue;
        private readonly CharacterManager cast;
        private readonly TextArchitect text;
        private readonly Dictionary<string, Character_Sprite> owned = new Dictionary<string, Character_Sprite>();
        private Operation pending;
        private long revision;

        internal bool CanTransfer => Bound && pending == null && revision == text.BuildRevision;

        private bool Bound => dialogue != null && dialogue == DialogueSystem.instance &&
            cast != null && cast == CharacterManager.instance && session == VNManager.PresentationSession.Presentation &&
            !dialogue.isRunningConversation && dialogue.conversationManager.conversation == null;

        internal StagePresenter(DialogueSystem dialogue, CharacterManager cast)
        {
            this.dialogue = dialogue;
            this.cast = cast;
            session = VNManager.PresentationSession.Presentation;
            if (!Application.isBatchMode || !Bound || cast.allCharacters.Length != 0 ||
                dialogue.conversationManager.architect.isBuilding)
                throw new InvalidOperationException("Stage trial requires an idle batch scene and empty cast.");
            text = dialogue.conversationManager.architect;
            revision = text.BuildRevision;
        }

        // Resolve every binding before touching any renderer. This slice preserves a growing roster.
        private List<Pose> Prepare(StageState state)
        {
            if (state == null || !Bound || pending != null || text.isBuilding ||
                revision != text.BuildRevision || cast.allCharacters.Length != owned.Count ||
                owned.Keys.Any(id => !state.Actors.Any(a => a.Id == id)))
                throw new InvalidOperationException("Incompatible scene, presentation or roster.");

            var poses = new List<Pose>();
            var names = new HashSet<string>();
            foreach (var actor in state.Actors)
            {
                var config = cast.GetCharacterConfig(actor.Definition, getOriginal: true);
                if (config.name != actor.Definition || !names.Add(actor.Id.ToLower()) ||
                    (config.characterType != Character.CharacterType.sprite &&
                     config.characterType != Character.CharacterType.spriteSheet))
                    throw new ArgumentException("Unknown or ambiguous sprite definition: " + actor.Definition);

                string path = cast.FormatCharacterPath(cast.characterPrefabPathFormat, actor.Definition);
                var prefab = Resources.Load<GameObject>(path);
                var root = prefab != null ? prefab.GetComponent<RectTransform>() : null;
                var animator = root != null ? root.GetComponentInChildren<Animator>() : null;
                var renderers = animator != null ? animator.transform.Find("Renderers") : null;
                if (renderers == null || root.GetComponent<CanvasGroup>() == null ||
                    renderers.childCount == 0 || actor.Sprites.Count > renderers.childCount)
                    throw new ArgumentException("Missing actor prefab or layer: " + actor.Id);

                if (owned.TryGetValue(actor.Id, out var view) && (view.root == null ||
                    view != cast.GetCharacter(actor.Id) || view.config.name != actor.Definition ||
                    view.layers.Count != renderers.childCount))
                    throw new InvalidOperationException("Stage actor replaced: " + actor.Id);

                var sprites = new Sprite[renderers.childCount];
                for (int i = 0; i < sprites.Length; i++)
                {
                    var image = renderers.GetChild(i).GetComponentInChildren<Image>();
                    if (image == null) throw new ArgumentException("Missing renderer: " + actor.Id);
                    string key = i < actor.Sprites.Count ? actor.Sprites[i] : null;
                    if (key == null) sprites[i] = image.sprite;
                    else if (!config.sprites.TryGetValue(key, out sprites[i]) || sprites[i] == null)
                        throw new ArgumentException("Missing sprite: " + actor.Definition + "/" + key);
                }
                poses.Add(new Pose { Target = actor, Prefab = root, Sprites = sprites });
            }
            return poses;
        }

        // The runner selects which show/hide operations use the legacy 0.3 second fade.
        // Position, scale, facing, sprite and tint inputs here must already be settled targets.
        internal Operation Present(StageState target, params string[] fadeActors)
        {
            if (!Bound || text.buildmethod != TextArchitect.Buildmethod.typewriter ||
                fadeActors.Any(id => !target.Actors.Any(a => a.Id == id)))
                throw new ArgumentException("Unsupported stage transition.");
            return Apply(target, true, fadeActors);
        }

        internal void Restore(StageState confirmed) => Apply(confirmed, false, Array.Empty<string>());

        internal Operation BeginRestore(StageState confirmed)
        {
            Restore(confirmed);
            return pending = new Operation(confirmed);
        }

        private Operation Apply(StageState target, bool animate, string[] fadeActors)
        {
            var poses = Prepare(target);
            var operation = new Operation(target);
            for (int i = 0; i < poses.Count; i++)
            {
                var pose = poses[i];
                var actor = pose.Target;
                if (!owned.TryGetValue(actor.Id, out var view))
                {
                    string name = actor.Id == actor.Definition ? actor.Id : actor.Id + " as " + actor.Definition;
                    view = (Character_Sprite)cast.CreateCharacter(name);
                    owned.Add(actor.Id, view);
                }

                view.displayName = actor.DisplayName;
                view.SetPriority(actor.Priority, autoSortCharactersOnUI: false);
                view.root.SetAsLastSibling();
                view.SetScale(actor.Scale ?? pose.Prefab.localScale);
                view.ApplyStagePose(actor.FacingLeft, actor.Highlighted, actor.Position, pose.Prefab);
                for (int layer = 0; layer < pose.Sprites.Length; layer++)
                {
                    view.SetSprite(pose.Sprites[layer], layer);
                    view.layers[layer].ApplyStageFacing(actor.FacingLeft);
                }

                var group = view.root.GetComponent<CanvasGroup>();
                float alpha = actor.Visible ? 1 : 0;
                if (fadeActors.Contains(actor.Id) && group.alpha != alpha)
                    operation.Fades.Add(group.DOFade(alpha, 0.3f).SetAutoKill(false).SetLink(group.gameObject));
                else view.isVisable = actor.Visible;
            }

            var speech = target.Speech;
            // ShowSpeakerName launches legacy highlighter and random mouth work. Use the settled label directly.
            dialogue.ApplySpeakerDataToDialogueContainer(speech.ActorId ?? speech.Speaker);
            var names = dialogue.dialogueContainer.nameContainer;
            dialogue.ischaracter = speech.Label.Length > 0;
            dialogue.isnarrator = !dialogue.ischaracter;
            names.nameText.text = speech.Label;
            if (dialogue.ischaracter) names.Show(speech.Label);
            else names.Hide();

            text.CharacterMod = speech.Speed;
            text.hurryUp = false;
            if (!animate)
            {
                text.RestoreSegment(speech.Prefix, speech.Text);
                revision = text.BuildRevision;
                return null;
            }

            pending = operation;
            if (speech.Prefix.Length == 0) operation.Reveal = text.Build(speech.Text);
            else
            {
                text.RestoreSegment("", speech.Prefix);
                operation.Reveal = text.Append(speech.Text);
            }
            revision = text.BuildRevision;
            return operation;
        }

        internal bool Current(Operation op) => op != null && op == pending && Bound &&
            revision == text.BuildRevision && (!text.isBuilding || text.OwnsBuild(op.Reveal)) &&
            op.Fades.All(t => t.IsActive()) && cast.allCharacters.Length == owned.Count &&
            owned.All(pair => pair.Value.root != null && cast.GetCharacter(pair.Key) == pair.Value);

        internal bool IsAnimating(Operation op) => Current(op) &&
            (text.isBuilding || op.Fades.Any(t => !t.IsComplete()));

        internal bool Hurry(Operation op)
        {
            if (!Current(op) || !text.OwnsBuild(op.Reveal)) return false;
            text.hurryUp = true;
            return true;
        }

        internal bool FastForward(Operation op)
        {
            if (!Current(op)) return false;
            if (text.OwnsBuild(op.Reveal)) text.ForceComplete();
            foreach (var fade in op.Fades) fade.Complete();
            return true;
        }

        // Only the runner may publish the returned target after checking its own step.
        internal bool TryConfirm(Operation op, out StageState result)
        {
            result = null;
            if (!Current(op) || text.isBuilding || op.Fades.Any(t => !t.IsComplete()) ||
                text.currentText != op.Target.Speech.Prefix + op.Target.Speech.Text ||
                text.tmpro.maxVisibleCharacters < text.tmpro.textInfo.characterCount)
                return false;
            pending = null;
            foreach (var fade in op.Fades) fade.Kill();
            result = op.Target;
            return true;
        }

        // Retire before cleanup. The caller may then restore a confirmed state or discard this scene.
        internal bool Cancel(Operation op)
        {
            if (op == null || op != pending) return false;
            pending = null;
            try
            {
                // The dialogue and the TMP host can disappear in either order.
                if (text.OwnsBuild(op.Reveal))
                {
                    text.hurryUp = false;
                    text.Stop();
                }
            }
            finally
            {
                foreach (var fade in op.Fades) fade.Kill();
            }
            return true;
        }
    }
}
#endif
