#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DIALOGUE;
using UnityEngine;

namespace VISUALNOVEL
{
    // Immutable operation results. A runner may retain a confirmed value across scene changes.
    // Actor list order is back to front, independent of priority (including ties and hidden actors).
    internal sealed class StageState
    {
        internal IReadOnlyList<StageActor> Actors { get; }
        internal StageSpeech Speech { get; }

        internal StageVisuals Visuals { get; }

        internal StageAudio Audio { get; }

        internal StageState WithAudio(StageAudio confirmed) =>
            new StageState(Actors, Speech, Visuals, confirmed ?? throw new ArgumentNullException(nameof(confirmed)));

        internal StageState WithVisuals(StageVisuals confirmed) =>
            new StageState(Actors, Speech, confirmed ?? throw new ArgumentNullException(nameof(confirmed)), Audio);

        internal StageState(IEnumerable<StageActor> actors, StageSpeech speech,
            StageVisuals visuals = null, StageAudio audio = null)
        {
            var ordered = actors.ToArray();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var actor in ordered)
                if (actor == null || !ids.Add(actor.Id))
                    throw new ArgumentException("Missing or duplicate stage actor.");
            if (speech == null || (speech.ActorId != null && !ordered.Any(a => a.Id == speech.ActorId)))
                throw new ArgumentException("Unresolved stage speaker.");
            Actors = Array.AsReadOnly(ordered);
            Speech = speech;
            Visuals = visuals;
            Audio = audio;
        }
    }

    internal sealed class StageActor
    {
        internal string Id { get; }
        internal string Definition { get; }
        internal string DisplayName { get; }
        internal bool Visible { get; }
        internal bool FacingLeft { get; }
        internal bool Highlighted { get; }
        internal int Priority { get; }
        // Null means use the authored prefab value, even after another pose occupied the view.
        internal Vector2? Position { get; }
        internal Vector3? Scale { get; }
        internal IReadOnlyList<string> Sprites { get; }

        internal StageActor(string id, string definition, string displayName, bool visible, bool facingLeft,
            bool highlighted, int priority, Vector2? position, Vector3? scale, params string[] sprites)
        {
            if (!ValidName(id) || !ValidName(definition) || displayName == null ||
                sprites == null || sprites.Any(s => s != null && string.IsNullOrWhiteSpace(s)))
                throw new ArgumentException("Invalid actor identity or sprite key.");
            if ((position is Vector2 p && (!Finite(p.x) || !Finite(p.y))) ||
                (scale is Vector3 s && (!Finite(s.x) || !Finite(s.y) || !Finite(s.z))))
                throw new ArgumentException("Non-finite actor pose.");

            Id = id;
            Definition = definition;
            DisplayName = displayName;
            Visible = visible;
            FacingLeft = facingLeft;
            Highlighted = highlighted;
            Priority = priority;
            Position = position;
            Scale = scale;
            Sprites = Array.AsReadOnly((string[])sprites.Clone());
        }

        private static bool ValidName(string name) =>
            !string.IsNullOrWhiteSpace(name) && !name.Contains(" as ");

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    internal sealed class StageSpeech
    {
        // Physical coordinates locate this displayed segment in one pinned edition only.
        // The runner retains its own next instruction and return stack.
        internal string Resource { get; }
        internal string Locale { get; }
        internal string Version { get; }
        internal int Line { get; }
        internal int Part { get; }
        internal string ActorId { get; }
        internal string Speaker { get; }
        internal string Label { get; }
        internal string Prefix { get; }
        internal string Text { get; }
        internal float Speed { get; }

        // The caller supplies already expanded strings. A text-only speaker has no actor ID.
        internal StageSpeech(DialogueSegmentSource source, string actorId, string speaker, string label,
            string prefix, string text, float speed)
        {
            if (source.Origin == null || source.Line < 1 || source.Segment < 1 ||
                string.IsNullOrWhiteSpace(speaker) || label == null || prefix == null || text == null ||
                !(speed > 0) || float.IsInfinity(speed))
                throw new ArgumentException("Invalid stage speech.");
            Resource = source.Origin.ResourceKey;
            Locale = source.Origin.Locale;
            Version = source.Origin.Version;
            Line = source.Line;
            Part = source.Segment;
            ActorId = actorId;
            Speaker = speaker;
            Label = label;
            Prefix = prefix;
            Text = text;
            Speed = speed;
        }
    }
}
#endif
