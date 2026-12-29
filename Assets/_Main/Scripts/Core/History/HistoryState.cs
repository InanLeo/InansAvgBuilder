using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

namespace History
{
    [System.Serializable]
    public class HistoryState
    {
        // Deliberately session-local. Deserialized log rows have no navigation authority.
        [System.NonSerialized] internal object reviewScope;
        [System.NonSerialized] internal long visit;
        public DialogueData dialogue;
        public List<CharacterData> characters;
        public List<AudioData> audio;
        public List<GraphicData> graphics;

        public static HistoryState Capture() => Capture(false);

        internal static HistoryState Capture(bool slot)
        {
            HistoryState state = new HistoryState();
            state.dialogue = DialogueData.Capture(); //capture of the dialogue data through dialogue daa container
            state.characters = slot ? CharacterData.CaptureForSlot() : CharacterData.Capture();//
            state.audio = AudioData.Capture();//
            state.graphics = GraphicData.Capture();//

            return state;
        }
        public void Load()
        {
            DialogueData.Apply(dialogue);
            CharacterData.Apply(characters);
            AudioData.Apply(audio);
            GraphicData.Apply(graphics);
        }
    }

}