#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using COMMANDS;
using VISUALNOVEL;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        internal const string VideoKey = "Dialogue Files/Natasha Dream DEMO";

        private sealed class MediaPlan
        {
            internal int Join;
            internal bool Wait, Immediate;
            internal float Speed, StartGain;
            internal StageVisuals Image;
            internal StageAudio Sound;
        }

        private readonly Dictionary<int, MediaPlan> mediaPlans = new();

        internal void BeginVideo(Conversation source)
        {
            Origin = source?.Origin;
            bool en = Origin?.Locale == "en";
            if (Started || SessionChanged || !VideoTrial || Origin == null || Origin.Parent != null ||
                source.GetProgress() != 0 || Origin.ResourceKey != VideoKey + (en ? "_eng" : "") ||
                (!en && Origin.Locale != "zh-Hans") || Origin.Version != (en
                    ? "96FE5D454C269D8834BEA1154EB58DC58FA1164A44858323679689A2B65C3B98"
                    : "3D40C88511DBAB50FEBEA24A519C326121BFCFB8148F2F9BABD6FC5459227111"))
            {
                Reject(Origin?.ResourceKey ?? VideoKey, 1, "视频试验仅支持已核实的版本。");
                return;
            }
            int index = en ? 286 : 289;
            lines = new DialogueLine[index + 2];
            lines[index] = DialogueParser.Parse(source.GetLines()[index]);
            lines[index + 1] = DialogueParser.Parse(source.GetLines()[index + 1]);
            Enter(index, 0);
        }

        // Only called after verifying the complete imported edition. The selected actor windows
        // start with an empty Cinematic depth and memory off, like the uninterrupted control.
        internal void PrepareMedia(Conversation source, CommandCatalog catalog)
        {
            var rows = source.GetLines();
            bool en = Origin.Locale == "en";
            if (VideoTrial)
            {
                int index = Current.Instruction;
                // A separate timing probe changes only this projection. Never edit the resource.
                Add(index, index + 1, index + 1, false, 0);
            }
            else if (!ActorTrial)
            {
                Add(1, 2, 2, false, 0);
                Add(4, 6, 5, false, 0);
            }
            else
            {
                if (prelude) Add(2, 2, 2, false, 0);
                bool memory = false;
                foreach (var (speech, toggleRow, picture) in en ? new[] { (215, 198, 210), (367, 365, 356) } :
                                           new[] { (217, 200, 212), (365, 363, 354) })
                {
                    var toggle = Project(toggleRow);
                    if (toggle.Name != "togglememory" || toggle.Issues != CommandIssue.None || toggle.Wait)
                    {
                        Reject(Current, "记忆滤镜指令不符合已核实样例。");
                        return;
                    }
                    memory = !memory;
                    Add(speech - 1, speech - 1, picture, memory, speech - 1);
                    if (Diagnostic != null) return;
                }
            }

            CommandProjection Project(int row) =>
                catalog.Project(Origin.ResourceKey, row, (waitProbe ? "[wait]" : "") + rows[row - 1]).First();

            void Add(int key, int join, int row, bool memory, int songRow)
            {
                if (Diagnostic != null) return;
                var call = Project(row);
                T Read<T>(CommandProjection c, string field) =>
                    (T)c.Values.Single(value => value.Field.Name == field).Value;

                // The reviewed -s and a bare -i before it leave both legacy defaults intact.
                bool background = ActorTrial && join != 2;
                string[] ignored = background ? new[] { "-i", "-s" } : new[] { "-s" };
                bool valid = VideoTrial ? call.Issues == CommandIssue.None :
                    call.Issues == CommandIssue.UnusedFlag &&
                    call.UnusedFlags.Select(f => f.Text).SequenceEqual(ignored) &&
                    !Read<bool>(call, "immediate") && Read<float>(call, "speed") == 1;
                if (!valid || call.Name != "SetLayerMedia" || call.Wait != waitProbe ||
                    Read<string>(call, "panel") != (background ? "Background" : "Cinematic") ||
                    Read<int>(call, "layer") != 0)
                {
                    Reject(Origin.ResourceKey, row, "不支持此舞台图层指令。");
                    return;
                }
                var path = (VideoTrial ? FilePaths.resources_backgroundVideos : FilePaths.resources_backgroundImages)
                    + Read<string>(call, "media");
                var layer = new StageLayer(0, path, VideoTrial, Read<bool>(call, "audio"));
                var plan = new MediaPlan
                {
                    Join = join, Wait = call.Wait, Immediate = Read<bool>(call, "immediate"),
                    Speed = Read<float>(call, "speed"), Sound = new StageAudio(),
                    Image = new StageVisuals(memory, false,
                        background ? new StagePanel("Background", layer) : new StagePanel("Background"),
                        new StagePanel("Cinematic", background ? new StageLayer(0) : layer),
                        new StagePanel("ForeGround"))
                };
                if (songRow > 0)
                {
                    var song = Project(songRow);
                    if (song.Name != "playsong" || song.Issues != CommandIssue.None || song.Wait)
                    {
                        Reject(Origin.ResourceKey, songRow, "不支持此持续音轨指令。");
                        return;
                    }
                    plan.StartGain = Read<float>(song, "startVolume");
                    plan.Sound = new StageAudio(new StageTrack(Read<int>(song, "channel"),
                        FilePaths.resources_music + Read<string>(song, "song"), Read<bool>(song, "loop"),
                        Read<float>(song, "volume"), Read<float>(song, "pitch")));
                }
                mediaPlans.Add(key, plan);
            }
        }
    }
}
#endif
