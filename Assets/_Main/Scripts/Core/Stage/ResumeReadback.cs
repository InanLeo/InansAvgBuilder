#if UNITY_EDITOR
using System.Linq;
using CHARACTERS;
using DIALOGUE;
using UnityEngine;
using UnityEngine.Video;

namespace VISUALNOVEL
{
    // A detached candidate cannot prove rendering. Inspect the materialized scene separately,
    // after operation confirmation and deferred destruction, before any ready signal.
    internal static class ResumeReadback
    {
        internal static bool Matches(StageState target, out string issue) => Inspect(target, false, out issue);

        internal static bool MatchesOpening(StageState target, out string issue) => Inspect(target, true, out issue);

        private static bool Inspect(StageState target, bool opening, out string issue)
        {
            issue = "unbound-stage";
            if (target?.Visuals == null || target.Audio == null || DialogueSystem.instance == null ||
                CharacterManager.instance == null || GraphicPanelManager.instance == null ||
                MemoryController.instance == null || MaterialSwitchController.instance == null ||
                AudioManager.instance == null) return false;

            issue = "unsettled-dialogue";
            var game = DialogueSystem.instance;
            var text = game.conversationManager.architect;
            var label = game.dialogueContainer.nameContainer.nameText;
            var speech = target.Speech;
            if (text.isBuilding || text.tmpro == null || label == null || label.text != speech.Label ||
                label.isActiveAndEnabled != (speech.Label.Length != 0) || !game.PresentsDialogue ||
                text.tmpro.text != speech.Prefix + speech.Text ||
                text.tmpro.maxVisibleCharacters < text.tmpro.textInfo.characterCount) return false;

            issue = "unsettled-actor";
            var actors = CharacterManager.instance.allCharacters;
            if (actors.Length != target.Actors.Count) return false;
            int prior = -1;
            foreach (var spec in target.Actors)
            {
                var actor = actors.FirstOrDefault(c => c.name == spec.Id) as Character_Sprite;
                if (actor?.root == null || actor.config.name != spec.Definition || actor.displayName != spec.DisplayName ||
                    actor.isVisable != spec.Visible || actor.highlighted != spec.Highlighted ||
                    actor.isFacingLeft != spec.FacingLeft || actor.priority != spec.Priority ||
                    actor.root.GetSiblingIndex() <= prior ||
                    actor.root.GetComponent<CanvasGroup>()?.alpha != (spec.Visible ? 1 : 0) ||
                    !SettledPose(actor, spec) ||
                    !spec.Scale.HasValue || actor.root.localScale != spec.Scale.Value ||
                    actor.layers.Count != spec.Sprites.Count) return false;
                prior = actor.root.GetSiblingIndex();
                foreach (var layer in actor.layers)
                {
                    if (layer.layer < 0 || layer.layer >= spec.Sprites.Count || layer.renderer == null ||
                        layer.isTransitioningLayer || layer.isChangingColor || layer.isLevelingAlphas || layer.isFlipping ||
                        spec.Sprites[layer.layer] == null || !LayerMatches(actor, spec, layer) ||
                        !actor.config.sprites.TryGetValue(spec.Sprites[layer.layer], out var sprite) ||
                        sprite == null || layer.renderer.sprite != sprite ||
                        layer.renderer.transform.localScale.x != (spec.FacingLeft ? 1 : -1) ||
                        Mathf.Abs(layer.renderer.color.r - (spec.Highlighted ? 1 : .65f)) > .001f) return false;
                }
            }

            issue = "unsettled-visuals";
            var overlay = MemoryController.instance;
            var crt = MaterialSwitchController.instance.StageCrt;
            var panels = GraphicPanelManager.instance.allPanels;
            if (!overlay.StageReady || overlay.StageEnabled != target.Visuals.Memory ||
                overlay.StageAlpha != (target.Visuals.Memory ? 1 : 0) || crt == null ||
                crt.isActive != target.Visuals.Crt || panels.Length != target.Visuals.Panels.Count) return false;
            for (int i = 0; i < panels.Length; i++)
            {
                var plan = target.Visuals.Panels[i];
                var panel = panels[i];
                if (panel.panelName != plan.Name || panel.layers.Count != plan.Layers.Count) return false;
                int order = -1;
                for (int j = 0; j < plan.Layers.Count; j++)
                {
                    var spec = plan.Layers[j];
                    var layer = panel.layers[j];
                    if (layer.layerDepth != spec.Depth || layer.panel == null || layer.panel.GetSiblingIndex() <= order ||
                        layer.oldGraphics.Count != 0 || layer.panel.childCount != (spec.Empty ? 0 : 1) ||
                        !Bound(spec, layer.currentGraphic, opening)) return false;
                    order = layer.panel.GetSiblingIndex();
                }
            }

            issue = "unsettled-audio";
            var sound = AudioManager.instance;
            if (sound.channels.Values.Any(c => c.trackContainer == null) ||
                sound.channels.Values.Sum(c => c.trackContainer.GetComponentsInChildren<AudioSource>(true).Length) !=
                    target.Audio.Tracks.Count) return false;
            foreach (var spec in target.Audio.Tracks)
            {
                var channel = sound.TryGetChannel(spec.Channel);
                var track = channel?.activeTrack;
                var source = track?.StageSource;
                if (source == null || !source.isActiveAndEnabled || source.transform.parent != channel.trackContainer ||
                    source.clip == null || source.clip != Resources.Load<AudioClip>(spec.Asset) ||
                    track.path != spec.Asset || source.outputAudioMixerGroup != sound.musicMixer ||
                    source.loop != spec.Loop || source.mute || !Mathf.Approximately(track.volumeCap, spec.Gain) ||
                    !Mathf.Approximately(source.volume, spec.Gain) || !Mathf.Approximately(source.pitch, spec.Pitch))
                    return false;
            }
            issue = null;
            return true;
        }

        private static bool SettledPose(Character_Sprite actor, StageActor spec)
        {
            if (!spec.Position.HasValue || actor.targetPosition != spec.Position.Value || actor.isMoving ||
                actor.isRevealing || actor.isHiding || actor.isFlipping || actor.isChangingColor ||
                actor.isHighlighting || actor.isUnHighlighting || DG.Tweening.DOTween.IsTweening(actor.root) ||
                DG.Tweening.DOTween.IsTweening(actor.root.GetComponent<CanvasGroup>())) return false;

            // ApplyStagePose starts with the prefab span. Deriving it from a drifting live rect
            // could certify the wrong size. Use the same normalized coordinates as Character.SetPosition.
            var cast = CharacterManager.instance;
            string key = cast.FormatCharacterPath(cast.characterPrefabPathFormat, spec.Definition);
            var prefab = Resources.Load<GameObject>(key);
            var rect = prefab != null ? prefab.GetComponent<RectTransform>() : null;
            if (rect == null) return false;
            Vector2 span = rect.anchorMax - rect.anchorMin;
            Vector2 min = Vector2.Scale(Vector2.one - span, spec.Position.Value);
            return actor.root.anchorMin == min && actor.root.anchorMax == min + span;
        }

        // A correctly named sprite can be attached to a disabled Image, an inactive ancestor,
        // or an invisible group. Inspect the leaf and its effective canvas chain. An authored
        // empty slot needs no pixels. A hidden cast member must still retain its sprite keys.
        private static bool LayerMatches(Character_Sprite actor, StageActor spec, CharacterSpriteLayer layer)
        {
            var image = layer.renderer;
            if (!image.transform.IsChildOf(actor.root) || image.overrideSprite != image.sprite) return false;
            if (spec.Sprites[layer.layer] == "empty") return true;
            if (!image.isActiveAndEnabled || image.canvas == null || !image.canvas.isActiveAndEnabled)
                return !spec.Visible;

            float opacity = image.color.a * image.canvasRenderer.GetAlpha();
            for (Transform item = image.transform; item != null; item = item.parent)
            {
                bool stop = false;
                foreach (var group in item.GetComponents<CanvasGroup>())
                {
                    if (!group.isActiveAndEnabled) continue;
                    opacity *= group.alpha;
                    stop |= group.ignoreParentGroups;
                }
                if (stop) break;
            }
            return Mathf.Approximately(opacity, spec.Visible ? 1f : 0f);
        }

        private static bool Bound(StageLayer spec, GraphicObject graphic, bool opening)
        {
            if (spec.Empty) return graphic == null;
            if (graphic?.renderer == null || !graphic.renderer.isActiveAndEnabled ||
                graphic.graphicPath != spec.Asset || graphic.isVideo != spec.Video || graphic.useAudio != spec.Audio)
                return false;
            Texture expected;
            if (spec.Video)
            {
                var player = graphic.video;
                if (!player.isPrepared || !player.isPlaying || player.frame < 0 || player.clip == null ||
                    player.clip != Resources.Load<VideoClip>(spec.Asset) || player.targetTexture == null ||
                    !player.targetTexture.IsCreated() || graphic.audio == null ||
                    player.GetTargetAudioSource(0) != graphic.audio) return false;
                expected = player.targetTexture;
            }
            else expected = Resources.Load<Texture>(spec.Asset);

            var view = graphic.renderer;
            var material = view.material;
            // The chapter renderer drops its transition material at fade completion. The
            // ordinary stage presenter retains a material and still requires both bindings.
            if (opening)
                return !spec.Video && expected != null && graphic.CanFinishFadeIn &&
                    material == view.defaultMaterial && view.texture == expected && view.mainTexture == expected &&
                    view.canvas != null && view.canvas.isActiveAndEnabled && view.color.a == 1 &&
                    view.canvasRenderer.GetAlpha() == 1 && view.canvasRenderer.GetInheritedAlpha() == 1;
            return expected != null && graphic.renderer.texture == expected && material != null &&
                material.HasProperty("_MainTex") && material.GetTexture("_MainTex") == expected &&
                material.GetFloat("_Blend") == 1 && material.GetFloat("_Alpha") == 1;
        }
    }
}
#endif
