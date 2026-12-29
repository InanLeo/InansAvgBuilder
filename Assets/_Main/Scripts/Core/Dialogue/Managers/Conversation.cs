
using System.Collections.Generic;

namespace DIALOGUE
{
    public class Conversation
    {
        private List<string> lines = new List<string>();
        private int progress = 0;
        private DialogueOrigin origin;
        internal PublishedAudio.Schedule Audio { get; set; }

        public DialogueOrigin Origin => origin != null && origin.Matches(lines) ? origin : null;

        internal void SetOrigin(DialogueOrigin value) => origin = value;
#if UNITY_EDITOR
        internal bool HasOriginRecord => origin != null;
#endif

        internal DialogueSegmentSource? SegmentSource(int localIndex, int segment)
        {
            var source = Origin;
            int? line = source?.SourceLine(localIndex);
            if (!line.HasValue) return null;
            return new DialogueSegmentSource(source, line.Value, segment);
        }

        public string file { get; private set; }
        public int fileStartIndex { get; private set; }
        public int fileEndIndex { get; private set; }


        public Conversation(List<string> lines, int progress = 0, string file = "", int fileStartIndex = -1, int fileEndIndex = -1)
        {
            this.lines = lines;
            this.progress = progress;
            this.file = file;

            if (fileStartIndex == -1)
            {
                fileStartIndex = 0;
            }

            if (fileEndIndex == -1)
            {
                fileEndIndex = lines.Count -1;
            }
           
            this.fileStartIndex = fileStartIndex;
            this.fileEndIndex = fileEndIndex;
        }

        public int GetProgress() => progress;
    
        public void SetProgress(int value) => progress = value;

        public void IncrementProgress() => progress++;

        public int Count => lines.Count;

        public List<string> GetLines() => lines;

        public string CurrentLine() => lines[progress];

        public bool HasReachEnd() => progress >= lines.Count;

        
    }
}
