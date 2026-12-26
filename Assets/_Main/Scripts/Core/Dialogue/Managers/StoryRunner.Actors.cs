#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using COMMANDS;
using UnityEngine;
using VISUALNOVEL;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        // Reviewed excerpts only. Fold the selected cast commands into settled targets without
        // executing handlers, playback or intervening story. Next points to the first selected
        // command after this speech. NextSpeech is its group's presentation boundary.
        private Dictionary<int, (StageActor[] Actors, int Next, int NextSpeech)> actorWindow;

        internal void BeginActors(Conversation source, CommandCatalog catalog) =>
            PrepareActors(source, catalog, false);

        private void PrepareActors(Conversation source, CommandCatalog catalog, bool detached)
        {
            if (Started) throw new InvalidOperationException();
            Origin = source?.Origin;
            if (!ActorTrial || (!detached && SessionChanged) || !ConversationManager.VerifiedYuri(source))
            {
                Reject(Origin?.ResourceKey ?? "未知来源", 1, "角色试验仅支持已核实的 Yuri 章节。");
                return;
            }

            bool en = Origin.Locale == "en";
            int[] speech = en ? new[] { 215, 217, 367 } : new[] { 217, 219, 365 };
            int[][] groups =
            {
                new[] { 55, 57, 59, 66, 73, 74, 81, 156, 157, 158, 180, 201, 202, 203, 204, 205, 206, 207, 208, 214, 215 }
                    .Select(n => !en || n < 156 ? n : n < 201 ? n - 1 : n - 2).ToArray(),
                new[] { speech[0] + 1 },
                en ? new[] { 219, 336, 347, 348, 349, 351, 352, 353, 354, 360, 361, 363, 364 } :
                     new[] { 221, 337, 345, 346, 347, 350, 351, 352, 353, 358, 359, 361, 362 }
            };
            var cast = new List<ActorPose>();
            lines = new DialogueLine[speech.Last()];
            actorWindow = new Dictionary<int, (StageActor[], int, int)>();
            var raw = source.GetLines();
            for (int i = 0; i < speech.Length; i++)
            {
                foreach (int row in groups[i])
                {
                    var commands = catalog.Project(Origin.ResourceKey, row, raw[row - 1]);
                    if (commands.Count == 0 || commands.Any(c => !ActorPose.Apply(c, cast)))
                    {
                        Reject(Origin.ResourceKey, row, "无法解析该角色或姿态指令。");
                        return;
                    }
                }
                int index = speech[i] - 1;
                var line = lines[index] = DialogueParser.Parse(raw[index]);
                if (!line.hasSpeaker || !line.hasDialogue || line.hasComands ||
                    !cast.Any(a => a.Id == line.speakerData.charName && a.Visible))
                {
                    Reject(Origin.ResourceKey, index + 1, "当前说话角色不在舞台上。");
                    return;
                }
                bool last = i + 1 == speech.Length;
                actorWindow.Add(index, (cast.Select(a => a.Freeze(line.speakerData.charName)).ToArray(),
                    last ? lines.Length : groups[i + 1][0] - 1, last ? lines.Length : speech[i + 1] - 1));
            }
            // The isolated history probe includes the opening narration before the selected excerpt.
            if (prelude)
            {
                lines[2] = DialogueParser.Parse(raw[2]);
                actorWindow.Add(2, (Array.Empty<StageActor>(), groups[0][0] - 1, speech[0] - 1));
            }
            Enter(prelude ? 2 : speech[0] - 1, 0);
        }

        // Scratch data exists only during preflight. No live actor or progress mutation.
        private sealed class ActorPose
        {
            internal string Id;
            internal bool Visible;
            private bool left = true;
            private Vector2? position;
            private Vector3? scale;
            private readonly string[] sprites = { "empty", "empty", "empty", "empty" };

            internal StageActor Freeze(string speaker) =>
                new StageActor(Id, Id, Id, Visible, left, speaker == Id, 0, position, scale, sprites);

            internal static bool Apply(CommandProjection command, List<ActorPose> cast)
            {
                var issues = command.Issues & ~CommandIssue.ReceiverUnverified;
                // A flag before a negative number is empty in the legacy reader. Its next
                // token supplies that same axis via positional fallback in these pinned rows.
                if (issues == CommandIssue.UnusedFlag && command.Definition?.Name == "setposition" &&
                    command.UnusedFlags.All(flag => command.Values.Any(value =>
                        flag.Text == "-" + value.Field.Name && value.Flag == null && value.Supplied &&
                        value.Value is float axis && axis < 0 &&
                        command.Tokens.SkipWhile(t => t != flag).Skip(1).FirstOrDefault() == value.Source)))
                    issues = CommandIssue.None;
                if (issues != CommandIssue.None || command.Wait || command.Definition == null) return false;
                object Value(string field) => command.Values.FirstOrDefault(v => v.Field.Name == field && v.Supplied)?.Value;
                string name = command.Definition.Name.ToLowerInvariant();
                if (name == "createcharacter")
                {
                    if (!(Value("actor") is string id) || cast.Any(a => a.Id == id)) return false;
                    cast.Add(new ActorPose { Id = id });
                    return true;
                }
                var pose = cast.FirstOrDefault(a => a.Id == command.Receiver?.Text);
                if (pose == null) return false;
                switch (name)
                {
                    case "show": pose.Visible = true; break;
                    case "hide": pose.Visible = false; break;
                    case "setleft": pose.left = true; break;
                    case "setright": pose.left = false; break;
                    case "setposition" when Value("x") is float x && Value("y") is float y:
                        pose.position = new Vector2(x, y);
                        break;
                    case "setscale" when Value("scale") is float size && size > 0:
                        pose.scale = Vector3.one * size;
                        break;
                    case "setsprite" when Value("layer") is int layer && layer >= 0 &&
                        layer < pose.sprites.Length && Value("sprite") is string sprite:
                        pose.sprites[layer] = sprite;
                        break;
                    default: return false;
                }
                return true;
            }
        }
    }
}
#endif
