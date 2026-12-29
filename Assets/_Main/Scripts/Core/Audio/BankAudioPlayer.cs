using System.Collections.Generic;
using DIALOGUE;
using UnityEngine;
using VISUALNOVEL;

// The scene owns event handles. Existing channels and mixer groups still own playback.
public sealed class BankAudioPlayer : MonoBehaviour
{
    private sealed class Handle
    {
        public string id;
        public BankSound sound;
        public AudioChannel channel;
        public AudioTrack track;
        public AudioSource source;
        public bool releasing;
        public float elapsed, initial;

        public bool Current => channel != null ? channel.activeTrack == track : source != null && !releasing;
        public void Release(bool immediate)
        {
            if (channel != null)
            {
                if (immediate) channel.ReleaseBank(track);
                else if (Current) channel.StopTrack(sound.fadeOut == 0);
            }
            else if (source)
            {
                if (immediate || sound.fadeOut == 0)
                {
                    source.Stop();
                    Destroy(source.gameObject);
                }
                initial = source.volume;
                elapsed = 0;
                releasing = true;
            }
        }
    }

    private readonly List<Handle> handles = new();
    private GoldfishAudioBank bank;
#if UNITY_EDITOR
    private BankSound audition;
    private void Awake()
    {
        if (FilePaths.DirectorRoot == null) return;
        var data = UnityEditor.SessionState.GetString("Goldfish.Director.Preview.sound", "");
        if (data.Length != 0) audition = JsonUtility.FromJson<BankSound>(data);
    }
#endif

    public static void Dispatch(string argument)
    {
        var scene = VNManager.instance;
        if (!scene || !AudioManager.instance) { Debug.LogError("No active game audio session."); return; }
        if (!scene.TryGetComponent(out BankAudioPlayer player)) player = scene.gameObject.AddComponent<BankAudioPlayer>();
        var cue = BankCue.Parse(argument);
        var schedule = DialogueSystem.instance?.conversationManager.conversation?.Audio;
        if (!player.Apply(cue, schedule?.Resolve(cue))) Debug.LogError("Invalid or unavailable audio cue " + argument);
    }

    internal static AudioClip Resolve(BankSound sound)
    {
        AudioClip clip;
        if (sound.ReplacementRequired)
        {
#if UNITY_EDITOR
            if (FilePaths.DirectorRoot == null) return null;
            var path = UnityEditor.AssetDatabase.GUIDToAssetPath(sound.guid);
            if (!path.StartsWith("Assets/_Main/Editor/GoldfishPlaceholderAudio/", System.StringComparison.Ordinal) ||
                sound.resource != BankSound.PlaceholderPrefix + sound.guid) return null;
            clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(path);
#else
            return null;
#endif
        }
        else clip = Resources.Load<AudioClip>(sound.resource);
#if UNITY_EDITOR
        if (clip && (!UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string guid, out long file) ||
            guid != sound.guid || file != sound.localId)) return null;
#endif
        return clip;
    }

    internal static void Restore(string id, BankSound sound)
    {
        var scene = VNManager.instance;
        if (!scene.TryGetComponent(out BankAudioPlayer player)) player = scene.gameObject.AddComponent<BankAudioPlayer>();
        var channel = AudioManager.instance.TryGetChannel(sound.Channel, true);
        if (channel.activeTrack?.bankEvent == id && JsonUtility.ToJson(channel.activeTrack.definition) == JsonUtility.ToJson(sound)) return;
        channel.StopTrack(true);
        var track = channel.PlayBank(Resolve(sound), sound);
        track.volume = sound.volume;
        track.bankEvent = id;
        track.definition = sound;
        player.handles.Add(new Handle { channel = channel, track = track, sound = sound, id = id });
    }

    public bool Apply(BankCue cue) => Apply(cue, null);

    private bool Apply(BankCue cue, BankSound frozen)
    {
        if (cue == null || !cue.Valid) return false;
        if (!bank) bank = Resources.Load<GoldfishAudioBank>(GoldfishAudioBank.Key);
        var sound = frozen ?? (bank ? bank.Find(cue.sound) : null);
#if UNITY_EDITOR
        if (audition != null && audition.id == cue.sound) sound = audition;
#endif
        if (sound == null || sound.kind != cue.kind || !sound.Valid || !sound.enabled) return false;
        var previous = handles.FindLast(h => h.id == cue.target && h.Current);
        if (cue.action != BankAction.Start)
        {
            if (previous == null || previous.sound.kind != cue.kind || previous.sound.Channel != sound.Channel) return false;
            if (cue.action == BankAction.Stop)
            {
                if (previous.sound.id != sound.id) return false;
                previous.Release(false);
                return true;
            }
        }

        var reader = DialogueSystem.instance?.autoReader;
        if (sound.Channel < 0 && !sound.loop && reader != null && reader.isOn && reader.skip)
        {
            previous?.Release(false);
            return true;
        }
        var clip = Resolve(sound);
        if (!clip) return false;
        var manager = AudioManager.instance;
        var next = new Handle { id = cue.id, sound = sound, initial = sound.Initial };
        if (sound.Channel >= 0)
        {
            next.channel = manager.TryGetChannel(sound.Channel, true);
            next.track = next.channel.PlayBank(clip, sound);
            next.track.bankEvent = cue.id;
            next.track.definition = sound;
        }
        else
        {
            previous?.Release(false);
            int count = 0;
            foreach (var h in handles)
                if (h.Current && h.sound.id == sound.id) count++;
            foreach (var h in handles)
                if (h.Current && (h.id == cue.id && sound.loop || count >= sound.limit && h.sound.id == sound.id))
                {
                    h.Release(true);
                    count--;
                }
            next.source = manager.PlaySoundEffect(clip, sound.kind == BankKind.Voice ? manager.voiceMixer : manager.sfxMixer,
                sound.Initial, sound.pitch, sound.loop);
        }
        handles.Add(next);
        return true;
    }

    private void Update()
    {
        for (int i = handles.Count - 1; i >= 0; --i)
        {
            var h = handles[i];
            if (h.channel != null)
            {
                // Keep the handle while it fades so scene exit also releases old tails.
                if (!h.track.Exists) handles.RemoveAt(i);
                continue;
            }
            if (!h.source) { handles.RemoveAt(i); continue; }
            float duration = h.releasing ? h.sound.fadeOut : h.sound.fadeIn;
            if (duration <= 0 || h.elapsed >= duration) continue;
            h.elapsed += Time.deltaTime;
            h.source.volume = Mathf.Lerp(h.initial, h.releasing ? 0 : h.sound.volume, h.elapsed / duration);
            if (h.releasing && h.elapsed >= duration) h.Release(true);
        }
    }

    private void OnDestroy()
    {
        if (AudioManager.instance)
            foreach (var handle in handles) handle.Release(true);
        handles.Clear();
    }
}
