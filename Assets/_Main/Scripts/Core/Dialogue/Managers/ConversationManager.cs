using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using COMMANDS;
using CHARACTERS;
using DIALOGUE.LogicalLines;

namespace DIALOGUE
{



    public partial class ConversationManager
    {
        private CharacterManager characterManager => CharacterManager.instance;

        private DialogueSystem dialogueSystem => DialogueSystem.instance;

        

        private Coroutine pendingLogic;
        internal string ReviewPrefix { get; private set; }
        internal int VisiblePart { get; private set; }
        internal bool Skipped => skipped;
        internal bool StableSpeech => isRunning && Presenting && CanAdvance && VisiblePart > 0 &&
            !isOnLogicalLine && !WaitingForCommand && !isWaitingOnAutuTimer && !architect.isBuilding &&
            architect.currentText == architect.fulltargetText && conversation != null &&
            !conversation.HasReachEnd() && !dialogueSystem.autoReader.QuickReading;

        private Coroutine process = null;
        public bool isRunning => process != null;
        public bool isOnLogicalLine { get; private set; } = false;

        public TextArchitect architect = null;
        private bool userPrompt = false;
        private bool revealRequested;
        internal double PromptStartedAt { get; private set; }
        private LogicalLineManager logicalLineManager;

        public Conversation conversation =>
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            VISUALNOVEL.VNManager.Session.ActiveChapter is StoryRunner active ? active.Chapter :
#endif
            (conversationQueue.isEmpty() ? null : conversationQueue.top);
        public int conversationProgress => conversation?.GetProgress() ?? -1;

        private ConversationQueue conversationQueue;

        // A segment waiting on its signal has not replaced the visible segment yet.
        public DialogueSegmentSource? CurrentSegment { get; private set; }
        public DialogueSegmentSource? PendingSegment { get; private set; }

        private ReadLedger ledger;
        private bool awaitingAdvance;
        private bool readAdvance;
        private bool skipped;
        internal int Presentation { get; private set; }

        // A legacy queue can be displaying speech even when its source is unknown.
        internal bool Presenting { get; private set; }
        internal bool CanAdvance => awaitingAdvance && !userPrompt && allowUserprompts;
        private CoroutineWrapper waitingCommand;
        internal bool WaitingForCommand => waitingCommand != null && !waitingCommand.isDone;

        internal void SkipCommand()
        {
            // A generic prompt could leak into new speech if the command finished this frame.
            if (!WaitingForCommand) return;
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            if (Route != null)
            {
                CommandManager.instance.EndOperation(waitingCommand.OperationId, true);
                return;
            }
#endif
            CommandManager.instance.StopCurrentProcess();
        }

        internal bool CanSkip => VN_Configuration.activeConfig?.skipUnreadText == true ||
            (CurrentSegment.HasValue && Ledger().HasRead(conversation, CurrentSegment));

        internal void SkipPresentation() => skipped = true;

        private void ResetPresentation()
        {
            Presentation++;
            awaitingAdvance = readAdvance = skipped = false;
        }

        private void RecordCompletion()
        {
            if (!readAdvance || skipped || !allowUserprompts || !CurrentSegment.HasValue ||
                dialogueSystem.Inputs.ReadingPaused || !dialogueSystem.PresentsDialogue ||
                architect.isBuilding || architect.buildmethod != TextArchitect.Buildmethod.typewriter ||
                !architect.tmpro.isActiveAndEnabled || architect.currentText != architect.fulltargetText ||
                architect.tmpro.textInfo.characterCount == 0 ||
                architect.tmpro.maxVisibleCharacters < architect.tmpro.textInfo.characterCount) return;

            // Storage failure leaves the segment unread. It must never block the existing advance.
            Ledger().TryMark(conversation, CurrentSegment);
        }

        private ReadLedger Ledger()
        {
            if (ledger == null)
            {
                var manifest = Resources.Load<TextAsset>(DialogueSegmentMap.Resource);
                DialogueSegmentMap.TryCreate(manifest?.text, Resources.Load<TextAsset>, out var map, out _);
                ledger = new ReadLedger(map);
            }

            return ledger;
        }

        private void ClearSegmentSource()
        {
            ResetPresentation();
            Presenting = false;
            ReviewPrefix = null;
            VisiblePart = 0;
            waitingCommand = null;
            CurrentSegment = null;
            PendingSegment = null;
        }

        public bool allowUserprompts = true;
        public ConversationManager(TextArchitect architect)
        {
            this.architect = architect;
            dialogueSystem.onUserPrompt_Next += Onuserprompt_Next;

            logicalLineManager = new LogicalLineManager();

            conversationQueue = new ConversationQueue();
        }

        public Conversation[] GetConversationQueue() =>
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            VISUALNOVEL.VNManager.Session.ActiveChapter is StoryRunner active ? active.Chapters :
#endif
            conversationQueue.GetReadonly();

        public void Enqueue(Conversation conversation) => conversationQueue.Enqueue(conversation);
        public void EnqueuePriority(Conversation conversation) => conversationQueue.EnqueuePriority(conversation);

        private void Onuserprompt_Next()
        {
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            if (Route != null)
            {
                if (WaitingForCommand) { SkipCommand(); return; }
                if (!architect.isBuilding && !awaitingAdvance) return;
            }
#endif
#if UNITY_EDITOR
            if (Trial != null)
            {
                if (Trial.ChapterTrial) ConfirmTrial(Trial);
                return;
            }
#endif
            if (allowUserprompts)
            {
                if (architect.isBuilding)
                    revealRequested = true;
                else
                {
                    if (!userPrompt)
                        readAdvance = awaitingAdvance && dialogueSystem.ReadPrompt && dialogueSystem.autoReader?.skip != true;
                    userPrompt = true;
                }
            }
            
        }

        public Coroutine StartConversation(Conversation conversation)
        {
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            if (Route != null) return StartYuriRoute(Route, conversation);
#endif
#if UNITY_EDITOR
            if (Trial != null) return StartTrial(Trial, conversation);
#endif
            dialogueSystem.RestoreUserView();
            if (History.HistoryManager.instance && History.HistoryManager.instance.isViewHistory)
                History.HistoryManager.instance.EndReviewRange();
            StopConversation();
            userPrompt = false;
            revealRequested = false;
            PromptStartedAt = Time.realtimeSinceStartupAsDouble;
            conversationQueue.Clear();

            Enqueue(conversation);

            process = dialogueSystem.StartCoroutine(RunningConversation());
            
            return process;

        }

        internal void Release()
        {
            ClearSegmentSource();
            // Unity stops the owning scene's coroutines when it destroys the dialogue object.
            process = null;
            conversationQueue.Clear();
        }

        public void StopConversation()
        {
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            if (Route != null)
            {
                Route.Cancel();
                CancelChapterOperations();
            }
#endif
            if (pendingLogic != null) dialogueSystem.StopCoroutine(pendingLogic);
            pendingLogic = null;
            isOnLogicalLine = false;
            isWaitingOnAutuTimer = false;
            userPrompt = revealRequested = false;
            ClearSegmentSource();
#if UNITY_EDITOR
            if (Trial != null) StopTrial(Trial);
#endif
            if (!isRunning)
            {
                return;
            }

            dialogueSystem.StopCoroutine(process);
                process = null;
        }

        internal readonly struct SpeechWait
        {
            internal readonly string ReviewPrefix, Text;
            internal readonly int Part;
            internal readonly bool Skipped;
            internal readonly float BaseSpeed, Modifier;

            internal SpeechWait(string reviewPrefix, string text, int part, bool skipped, float baseSpeed, float modifier)
            {
                ReviewPrefix = reviewPrefix;
                Text = text;
                Part = part;
                Skipped = skipped;
                BaseSpeed = baseSpeed;
                Modifier = modifier;
            }
        }

        internal void ResumeSpeech(Conversation head, SpeechWait wait)
        {
            StopConversation();
            conversationQueue.Clear();
            Enqueue(head);
            ReviewPrefix = wait.ReviewPrefix;
            VisiblePart = wait.Part;
            Presenting = true;
            skipped = wait.Skipped;
            CurrentSegment = head.SegmentSource(head.GetProgress(), VisiblePart);
            architect.baseSpeed = wait.BaseSpeed;
            architect.CharacterMod = wait.Modifier;
            architect.RestoreSegment("", wait.Text);
            PromptStartedAt = Time.realtimeSinceStartupAsDouble;
            process = dialogueSystem.StartCoroutine(RunningConversation(VisiblePart));
        }

        IEnumerator RunningConversation(int restoredPart = 0)
        {
            while(!conversationQueue.isEmpty())
            {
                Conversation currentConversation = conversation;

                if (currentConversation.HasReachEnd())
                {
                    conversationQueue.Dequeue();
                    continue;
                }
                string rawLine = conversation.CurrentLine(); 
                //Debug.Log(i);
                // Debug.Log(conversation.Count);

                if (string.IsNullOrWhiteSpace(rawLine))
                {
                    TryAdanceConversation(currentConversation);
                    continue;
                }
                    

                DialogueLine line = DialogueParser.Parse (rawLine);


                if (restoredPart == 0 && logicalLineManager.TryGetLogic(line, out Coroutine logic))
                {
                    isOnLogicalLine = true;
                    pendingLogic = logic;
                    yield return logic;
                    pendingLogic = null;
                }
                else
                {
                    // At a restored final wait, entry effects and same-line commands already ran.
                    // For an intermediate A/C wait, start at the next segment's input signal.
                    bool finished = restoredPart > 0 && restoredPart == line.dialoguesData.segments.Count;
                    if (restoredPart > 0)
                    {
                        if (!finished)
                            yield return BuildLineSegments(currentConversation, currentConversation.GetProgress(),
                                line.dialoguesData, restoredPart);
                        restoredPart = 0;
                    }
                    else if (line.hasDialogue)
                    {
                        currentConversation.Audio?.Fire(currentConversation.GetProgress() + 1, false);
                        yield return Line_RunDialogue(currentConversation, line);
                    }


                    if (!finished && line.hasComands)
                        yield return Line_RunCommands(line);

                    if (line.hasDialogue)
                    {
                        //wait for userinput
                        yield return WaitForUserInput();

                        CommandManager.instance.StopAllprocess();

                        dialogueSystem.OnSystemPrompt_Clear();
                        currentConversation.Audio?.Fire(currentConversation.GetProgress() + 1, true);
                    }
                }

                ClearSegmentSource();
                TryAdanceConversation(currentConversation);
                isOnLogicalLine =false;
            }

            process = null;

        }

        private void TryAdanceConversation(Conversation conversation)
        {
            conversation.IncrementProgress();

            if (conversation != conversationQueue.top)
            {
                return;
            }

            if (conversation.HasReachEnd())
            {
                conversationQueue.Dequeue();
            }
        }

        IEnumerator Line_RunDialogue(Conversation owner, DialogueLine line)
        {
            if (line.hasSpeaker)
            {
                HandleSpeakerLogic(line.speakerData);
            }

            if (!dialogueSystem.dialogueContainer.isVisable)
            {
                dialogueSystem.dialogueContainer.Show();
            }

            yield return BuildLineSegments(owner, owner.GetProgress(), line.dialoguesData);

        }


        private void HandleSpeakerLogic(DL_SPEAKER_DATA speakerData)
        {
            bool characterMustBeCreated = (speakerData.makeCharacterEnter || speakerData.isCastingPosition || speakerData.isCastingExpression);

            Character character = characterManager.GetCharacter(speakerData.charName, createIfDoesNotExist: characterMustBeCreated);

            if (speakerData.makeCharacterEnter && (!character.isVisable) && !character.isRevealing)
            {               
                    character.Show();
            }

            // Add character name to the UI
            dialogueSystem.ShowSpeakerName(TagManager.Inject(speakerData.displayName));

            DialogueSystem.instance.ApplySpeakerDataToDialogueContainer(speakerData.charName);

            //casting position
            if (speakerData.isCastingPosition)
            {
                character.SetPosition(speakerData.castPosition);
            }

            //casting expression
            if (speakerData.isCastingExpression)
            {
                foreach (var ce in speakerData.castExpression)
                {
                    character.OnReceiveCastingExpression(ce.layer, ce.expression);
                }
            }
        }


        IEnumerator Line_RunCommands(DialogueLine line)
        {
            List<DL_COMMAND_DATA.Command> commands = line.commandData.commands;

            foreach(DL_COMMAND_DATA.Command command in commands)
            {
                if(command.waitForCompletionm == true || command.name == "wait")
                {
                    CoroutineWrapper cw = CommandManager.instance.Execute(command.name, command.arguments);

                    waitingCommand = cw;
                    while (!cw.isDone)
                    {
                        if (userPrompt)
                        {
                            CommandManager.instance.StopCurrentProcess();
                            userPrompt = false;
                        }
                        yield return null;
                    }
                    waitingCommand = null;
                }
                else
                {
                    CommandManager.instance.Execute(command.name, command.arguments);

                }
            
            }
            yield return null;
        }

        IEnumerator BuildLineSegments(Conversation owner, int localIndex, DL_DIALOGUE_DATA line, int start = 0)
        {
            for(int i = start; i < line.segments.Count; i++)
            {
                DL_DIALOGUE_DATA.DIALOGUE_SEGMENT segment = line.segments[i];

                PendingSegment = owner.SegmentSource(localIndex, i + 1);
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                var runner = Route;
                var signal = runner?.Current;
#endif
                yield return WaitForDialogueSegmentSignalToBeTriggered(segment);
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                if (runner != null && !AcceptSignal(runner, signal, localIndex, i)) yield break;
                var reveal = runner?.Current;
#endif
                ResetPresentation();
                Presenting = true;
                VisiblePart = i + 1;
                CurrentSegment = PendingSegment;
                PendingSegment = null;

                yield return BuildDialogue(segment.dialogues, segment.appendText);
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                if (runner != null && (runner != Route || !runner.Complete(reveal))) yield break;
#endif
            }

        }

        public bool isWaitingOnAutuTimer { get; private set; } = false;

        IEnumerator WaitForDialogueSegmentSignalToBeTriggered(DL_DIALOGUE_DATA.DIALOGUE_SEGMENT segment)
        {
            switch (segment.startSignal)
            {
                case DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal.S:
                    architect.CharacterMod = segment.speechSpeed;
                    break;
                case DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal.C:
                    architect.CharacterMod = segment.speechSpeed;
                    yield return WaitForUserInput();
                    dialogueSystem.OnSystemPrompt_Clear();
                    ReviewPrefix = null;
                    break;
                case DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal.A:
                    architect.CharacterMod = segment.speechSpeed;
                    yield return WaitForUserInput();
                    break;
                case DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal.WA:
                    architect.CharacterMod = segment.speechSpeed;
                    isWaitingOnAutuTimer = true;
                    
                    yield return new WaitForSeconds(segment.signalDelay);
                    isWaitingOnAutuTimer = false;
                    dialogueSystem.OnSystemPrompt_Clear();
                    break;
                case DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal.WC:
                    architect.CharacterMod = segment.speechSpeed;
                    isWaitingOnAutuTimer = true;
                    yield return new WaitForSeconds(segment.signalDelay);
                    isWaitingOnAutuTimer = false;
                    // WC replaces the displayed text without retiring the current review entry.
                    // Keep the already injected text, never replay commands or re-evaluate tags.
                    ReviewPrefix += architect.currentText;
                    break;
                default:
                    break;
            }

        }

        IEnumerator BuildDialogue(string dialogues, bool append = false)
        {
            PromptStartedAt = Time.realtimeSinceStartupAsDouble;
            dialogues = TagManager.Inject(dialogues);

            //build dialogue
            if (!append)
            {
                architect.Build(dialogues);

            }
            else
            {
                architect.Append(dialogues);
            }
            
            //wait for dialogue to build
            while (architect.isBuilding)
            {
                if (revealRequested || userPrompt)
                {
                    if (!architect.hurryUp)
                    {
                        architect.hurryUp = true;
                    }
                    else
                    {
                        architect.ForceComplete();
                    }

                    revealRequested = false;
                    userPrompt = false;
                }
                // Debug.Log("Dialogue is still building...");
                yield return null;
            }

            // Text may finish between the input callback and this coroutine's next tick.
            revealRequested = false;
        }

        IEnumerator WaitForUserInput()
        {
            PromptStartedAt = Time.realtimeSinceStartupAsDouble;
            awaitingAdvance = true;
            dialogueSystem.prormpt.Show();
            while (!userPrompt)
            {
                yield return null;
            }

            awaitingAdvance = false;
            RecordCompletion();
            readAdvance = false;
            dialogueSystem.prormpt.Hide();
            userPrompt = false;
        }
    }

}
