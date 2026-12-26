#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DIALOGUE;
using UnityEngine;

namespace VISUALNOVEL
{
    // Scene lifetime. AudioManager persists across Home, so it must not host this component.
    internal sealed class StageAudioPresenter : MonoBehaviour
    {
        internal sealed class Operation
        {
            internal StageAudio Target { get; }
            internal readonly List<Change> Changes = new List<Change>();
            internal Operation(StageAudio target) => Target = target;
        }

        internal sealed class Change
        {
            internal AudioChannel Channel;
            internal StageTrack Target;
            internal AudioTrack Before, After;

            internal bool Ready =>
                (Before == null || Before == After || Before.volume == 0) &&
                (After == null || After.volume == Target.Gain);
        }

        private readonly object owner = new object();
        private readonly Dictionary<AudioChannel, AudioTrack> current = new Dictionary<AudioChannel, AudioTrack>();
        private readonly HashSet<AudioChannel> created = new HashSet<AudioChannel>();
        private AudioManager manager;
        private object session;
        private Operation pending;

        private static bool Idle => DialogueSystem.instance != null && !DialogueSystem.instance.isRunningConversation &&
            DialogueSystem.instance.conversationManager.conversation == null;

        internal bool CanTransfer => Bound && pending == null;

        private bool Bound => this != null && isActiveAndEnabled && session == VNManager.PresentationSession.Presentation && Idle &&
            DialogueSystem.instance.gameObject == gameObject && manager != null &&
            manager == AudioManager.instance && manager.StageOwner == owner;

        internal static StageAudioPresenter Bind(AudioManager service)
        {
            if (!Application.isBatchMode || !Idle || service == null || service != AudioManager.instance ||
                service.musicMixer == null || service.StageOwner != null || service.channels.Values.Any(c => !c.StageIdle))
                throw new InvalidOperationException("Sustained audio requires an idle scene and empty channels.");

            var presenter = DialogueSystem.instance.gameObject.AddComponent<StageAudioPresenter>();
            presenter.session = VNManager.PresentationSession.Presentation;
            presenter.manager = service;
            service.StageOwner = presenter.owner;
            return presenter;
        }

        // Starting gain belongs to the operation, never to a snapshot or a reused source.
        internal Operation Present(StageAudio target, float startGain = 0) => Begin(target, startGain, false);
        internal Operation Restore(StageAudio target) => Begin(target, 0, true);

        private Operation Begin(StageAudio target, float startGain, bool immediate)
        {
            if (!Bound || pending != null || target == null)
                throw new InvalidOperationException("Busy or retired audio session.");
            if (!(startGain >= 0 && startGain <= 1)) throw new ArgumentException("Invalid starting gain.");

            var clips = new Dictionary<int, AudioClip>();
            foreach (var spec in target.Tracks)
            {
                var clip = Resources.Load<AudioClip>(spec.Asset);
                if (clip == null || clip.loadState == AudioDataLoadState.Failed)
                    throw new ArgumentException("Unavailable stage audio: " + spec.Asset);
                clips.Add(spec.Channel, clip);
            }

            var op = pending = new Operation(target);
            try
            {
                foreach (var spec in target.Tracks)
                {
                    var channel = manager.TryGetChannel(spec.Channel);
                    if (channel == null)
                    {
                        channel = manager.TryGetChannel(spec.Channel, true);
                        created.Add(channel);
                    }
                    current.TryGetValue(channel, out var prior);
                    var item = new Change { Channel = channel, Before = prior, Target = spec };
                    op.Changes.Add(item);
                    if (prior != null && prior.path == spec.Asset && prior.StageSource.clip == clips[spec.Channel])
                    {
                        item.After = prior;
                        continue;
                    }

                    // A provisional source lives under the actual channel but does not enter the legacy
                    // volume coroutine. The confirmed source stays registered until the operation commits.
                    item.After = new AudioTrack(clips[spec.Channel], spec.Loop, startGain, spec.Gain,
                        spec.Pitch, channel, manager.musicMixer, spec.Asset);
                    item.After.play();
                }
                foreach (var pair in current)
                    if (!clips.ContainsKey(pair.Key.channelIndex))
                        op.Changes.Add(new Change { Channel = pair.Key, Before = pair.Value });

                if (immediate) Advance(op, 1);
                return op;
            }
            catch
            {
                Cancel(op);
                throw;
            }
        }

        private void Update()
        {
            if (Current(pending)) Advance(pending, AudioManager.TRACK_TRANSITION_SPEED * Time.deltaTime);
        }

        private static void Advance(Operation op, float step)
        {
            foreach (var item in op.Changes)
            {
                if (item.Before != null && item.Before != item.After)
                    item.Before.volume = Mathf.MoveTowards(item.Before.volume, 0, step);
                if (item.After != null)
                    item.After.volume = Mathf.MoveTowards(item.After.volume, item.Target.Gain, step);
            }
        }

        internal bool FastForward(Operation op)
        {
            if (!Current(op)) return false;
            Advance(op, 1);
            return true;
        }

        internal bool Current(Operation op) => op != null && op == pending && Bound &&
            op.Changes.All(item => manager.TryGetChannel(item.Channel.channelIndex) == item.Channel &&
                item.Channel.activeTrack == item.Before &&
                (item.After == null || item.After.StageSource != null) &&
                (item.Before == null || item.Before.StageSource != null));

        internal bool Ready(Operation op) => Current(op) && op.Changes.All(item => item.Ready);

        internal bool TryConfirm(Operation op, out StageAudio confirmed)
        {
            confirmed = null;
            if (!Ready(op)) return false;

            pending = null;
            foreach (var item in op.Changes)
            {
                if (item.Before != item.After) Release(item.Before);
                item.Channel.SetStageTrack(owner, item.After);
                if (item.After == null)
                {
                    current.Remove(item.Channel);
                    RetireEmpty(item.Channel);
                    continue;
                }
                var spec = item.Target;
                item.After.SetStageParameters(spec.Loop, spec.Gain, spec.Pitch);
                current[item.Channel] = item.After;
            }
            confirmed = op.Target;
            return true;
        }

        internal bool Cancel(Operation op)
        {
            if (op == null || op != pending) return false;
            pending = null;
            foreach (var item in op.Changes)
            {
                if (item.After != item.Before) Release(item.After);
                if (item.Before?.StageSource != null) item.Before.volume = item.Before.volumeCap;
                if (item.Before == null) RetireEmpty(item.Channel);
            }
            return true;
        }

        private static void Release(AudioTrack track)
        {
            if (track?.StageSource == null) return;
            track.Stop();
            track.root.SetActive(false);
            Destroy(track.root);
        }

        private void RetireEmpty(AudioChannel channel)
        {
            if (!created.Remove(channel) || manager == null || manager.TryGetChannel(channel.channelIndex) != channel)
                return;
            manager.channels.Remove(channel.channelIndex);
            if (channel.trackContainer != null) Destroy(channel.trackContainer.gameObject);
        }

        private void OnDestroy()
        {
            if (pending != null) Cancel(pending);
            foreach (var pair in current)
            {
                Release(pair.Value);
                if (manager != null && manager.StageOwner == owner && pair.Key.activeTrack == pair.Value)
                    pair.Key.SetStageTrack(owner, null);
                RetireEmpty(pair.Key);
            }
            current.Clear();
            if (manager != null && manager.StageOwner == owner) manager.StageOwner = null;
        }
    }
}
#endif
