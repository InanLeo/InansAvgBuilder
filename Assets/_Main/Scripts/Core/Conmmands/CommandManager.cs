using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Reflection;
using System.Linq;
using System;
using UnityEngine.Events;
using CHARACTERS;
using static CHARACTERS.Character;

namespace COMMANDS
{

    public class CommandManager : MonoBehaviour
    {

        private const char SUB_COMMAND_IDENTIFIER = '.';

        public const string DATABASE_CHARACTERS_BASE = "characters";
        public const string DATABASE_CHARACTERS_SPRITE = "character_sprite";
        public const string DATABASE_CHARACTERS_LIVE2D = "characters_live2D";
        public const string DATABASE_CHARACTERS_Model3D = "characters_model3D";

        public static CommandManager instance { get; private set; }

        private CommandDatabase database;

        private Dictionary<string, CommandDatabase> subDatabase = new Dictionary<string, CommandDatabase>();

        private List<CommandProcess> activeProcess = new List<CommandProcess>();

        private CommandProcess topProcess => executing ?? activeProcess.LastOrDefault();

        // Explicitly enabled for the isolated chapter session. Legacy sessions retain their scheduler.
        private bool ownsOperations;
        private CommandProcess executing = null;
        private readonly Dictionary<Guid, Action<bool>> interruptions = new();

        internal void OnInterruption(Action<bool> finish)
        {
            if (executing == null || !activeProcess.Contains(executing))
                throw new InvalidOperationException("No active operation.");
            interruptions.Add(executing.ID, finish);
        }

#if UNITY_EDITOR
        internal bool CanAdoptOpening => !ownsOperations && activeProcess.Count == 0 && interruptions.Count == 0;
#endif

        internal void EnableOperationOwnership()
        {
            if (ownsOperations) return;
            if (activeProcess.Count != 0) throw new InvalidOperationException("Cannot adopt a live command batch.");
            ownsOperations = true;
        }

        internal bool EndOperation(Guid id, bool fastForward)
        {
            if (!ownsOperations) return false;
            var process = activeProcess.Find(p => p.ID == id);
            return Retire(process, fastForward ? CoroutineWrapper.Ending.FastForward : CoroutineWrapper.Ending.Cancelled);
        }

        internal bool HasPendingCommands => activeProcess.Count != 0;

        internal void CancelForLoad()
        {
            if (ownsOperations) { CancelOperations(); return; }
            // Fast-forward callbacks can change the stage. A session retirement must discard them.
            foreach (var command in activeProcess)
            {
                command.onTerminateAction = null;
                command.runningProcess?.Stop();
            }
            activeProcess.Clear();
        }

        internal void CancelOperations()
        {
            if (!ownsOperations) return;
            foreach (var operation in activeProcess.ToArray())
                Retire(operation, CoroutineWrapper.Ending.Cancelled);
        }

        private bool Retire(CommandProcess command, CoroutineWrapper.Ending reason, string failure = null)
        {
            if (command == null || !activeProcess.Remove(command)) return false;
            // Unlink before stopping or running user code. Reentry cannot acquire the same record twice.
            var handle = command.runningProcess;
            var callback = command.onTerminateAction;
            command.onTerminateAction = null;
            handle.Result = reason;
            handle.Failure = failure;
            if (reason == CoroutineWrapper.Ending.FastForward || reason == CoroutineWrapper.Ending.Cancelled)
                handle.Stop();
            else
                handle.isDone = true;
            if (interruptions.TryGetValue(command.ID, out var interrupt))
            {
                interruptions.Remove(command.ID);
                if (reason != CoroutineWrapper.Ending.Completed)
                    interrupt(reason == CoroutineWrapper.Ending.FastForward);
            }
            if (reason == CoroutineWrapper.Ending.Completed || reason == CoroutineWrapper.Ending.FastForward)
            {
                try { callback?.Invoke(); }
                catch (Exception error)
                {
                    handle.Result = CoroutineWrapper.Ending.Failed;
                    handle.Failure = error.GetBaseException().Message;
                }
            }
            return true;
        }

#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
        internal Guid ExecutingId => executing?.ID ?? Guid.Empty;
        internal bool OwnsOperations => ownsOperations;

        internal void ReleaseOperationOwnership()
        {
            CancelOperations();
            if (activeProcess.Count != 0 || interruptions.Count != 0)
                throw new InvalidOperationException("指令尚未结束，无法交接会话。");
            ownsOperations = false;
        }

        // Drive nested iterators in the handler's scope, leaving engine waits to Unity. A parallel
        // operation registering a callback after yielding must still bind to its own command.
        private IEnumerator RunOwned(CommandProcess command)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(WaitingProcessToCompelete(command.command, command.args));
            while (stack.Count > 0 && !command.runningProcess.isDone)
            {
                var previous = executing;
                object yielded = null;
                bool moved = false;
                string failure = null;
                try
                {
                    executing = command;
                    var cursor = stack.Peek();
                    moved = cursor.MoveNext();
                    if (moved) yielded = cursor.Current;
                    else (stack.Pop() as IDisposable)?.Dispose();
                }
                catch (Exception error) { failure = error.GetBaseException().Message; }
                finally { executing = previous; }

                if (failure != null)
                {
                    Retire(command, CoroutineWrapper.Ending.Failed, failure);
                    yield break;
                }
                if (!moved) continue;
                if (yielded is IEnumerator nested && !(yielded is CustomYieldInstruction))
                    stack.Push(nested);
                else
                    yield return yielded;
            }
            Retire(command, CoroutineWrapper.Ending.Completed);
        }
#endif

        private void Awake()
        {
            if (instance == null)
            {
                instance = this;

                database = new CommandDatabase(subDatabase);
                Register(database);
            }
            else
            {
                DestroyImmediate(gameObject);
            }

        }

        public CommandCatalog Contracts => new CommandCatalog(database);

#if UNITY_EDITOR
        internal bool TrySetTrialName(string command, string literal)
        {
            if (command != "SetPlayerName" || !(database.GetCommand(command) is Action<string> setName))
                return false;
            setName(literal);
            return true;
        }
#endif

        internal static CommandDatabase Register(CommandDatabase database)
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            Type[] extensionTypes = assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(CMD_DatabaseExtension))).ToArray();

            foreach (Type extension in extensionTypes)
            {
                MethodInfo extendMethod = extension.GetMethod("Extend");
                extendMethod.Invoke(null, new object[] { database });
            }
            return database;
        }

        private void OnDestroy()
        {
            if (instance != this)
                return;

            // Unity stops these coroutines on unload. Skip handlers would apply final poses to a retiring scene.
            foreach (var process in activeProcess)
            {
                if (process.runningProcess == null) continue;
                process.runningProcess.isDone = true;
                if (ownsOperations)
                {
                    process.runningProcess.Result = CoroutineWrapper.Ending.Cancelled;
                    process.onTerminateAction = null;
                }
            }
            activeProcess.Clear();
            interruptions.Clear();
            instance = null;
        }

        public CoroutineWrapper Execute(string commandName, params string[] args)
        {
            if (commandName.Contains(SUB_COMMAND_IDENTIFIER))
            {
                return ExecuteSubCommand(commandName, args);
            }

            Delegate command = database.GetCommand(commandName);

            if (command == null)
            {
                return null;
            }

            return StartProcess(commandName, command, args);



        }

        private CoroutineWrapper ExecuteSubCommand(string commandName, params string[] args)
        {
            string[] parts = commandName.Split(SUB_COMMAND_IDENTIFIER);
            string databaseName = string.Join(SUB_COMMAND_IDENTIFIER, parts.Take(parts.Length - 1));
            string subComandName = parts.Last();

            if (subDatabase.ContainsKey(databaseName))
            {
                Delegate command = subDatabase[databaseName].GetCommand(subComandName);
                if(command != null)
                {
                    return StartProcess(commandName, command, args);
                }
                else
                {
                    Debug.LogError($"no command called '{subComandName}' was found in sub database '{databaseName}'");
                    return null;
                }
            }

            string characterName = databaseName;
            //if we've made it here then we should try to run as a character command
            if (CharacterManager.instance.HasCharacter(characterName))
            {
                List<string> newArgs = new List<string>(args);
                newArgs.Insert(0, characterName);
                args = newArgs.ToArray();
      
                return ExcuteCharacterCommand(subComandName, args);
            }

            Debug.LogError($"No sub database call'{databaseName}' exists! command'{subComandName}' can not be called");
            return null;

        }

        private CoroutineWrapper ExcuteCharacterCommand(string commandName, params string[] args)
        {
            Delegate command = null;

            CommandDatabase db = subDatabase[DATABASE_CHARACTERS_BASE];
            if (db.HasCommand(commandName))
            {
                command = db.GetCommand(commandName);
                return StartProcess(commandName, command, args);
            }

            CharacterConfigData characterConfigData = CharacterManager.instance.GetCharacterConfig(args[0]);
            switch (characterConfigData.characterType)
            {
                case Character.CharacterType.sprite:
                case Character.CharacterType.spriteSheet:
                    db = subDatabase[DATABASE_CHARACTERS_SPRITE];
                    break;
                case Character.CharacterType.Live2D:
                    db = subDatabase[DATABASE_CHARACTERS_LIVE2D];
                    break;
                case Character.CharacterType.Model3D:
                    db = subDatabase[DATABASE_CHARACTERS_Model3D];
                    break;
            }

            command = db.GetCommand(commandName);

            if(command != null)
            {
                return StartProcess(commandName, command, args);
            }

            Debug.LogError($"command manager was unable to execute command '{commandName}' on character '{args[0]}', The character name or command might be in valid");

            return null;
        }


        private CoroutineWrapper StartProcess(string commandName, Delegate command, string[] args)
        {
            System.Guid processID = System.Guid.NewGuid();
            CommandProcess cmd = new CommandProcess(processID, commandName, command, null, args, null);
            activeProcess.Add(cmd);

            if (ownsOperations)
            {
                var handle = cmd.runningProcess = new CoroutineWrapper(this, null) { OperationId = cmd.ID };
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                handle.Attach(StartCoroutine(RunOwned(cmd)));
#else
                handle.Attach(StartCoroutine(RunningProcess(cmd)));
#endif
                return handle;
            }
            Coroutine co = StartCoroutine(RunningProcess(cmd));

            cmd.runningProcess = new CoroutineWrapper(this, co);

            return cmd.runningProcess;

        }

        public void StopCurrentProcess()
        {
            if (topProcess != null)
            {
                KillProcess(topProcess);
            }
        }

        public void StopAllprocess()
        {
            if (ownsOperations)
            {
                foreach (var operation in activeProcess.ToArray())
                    Retire(operation, CoroutineWrapper.Ending.FastForward);
                return;
            }
            foreach(var c in activeProcess)
            {
                if(c.runningProcess != null && !c.runningProcess.isDone)
                {
                    c.runningProcess.Stop();

                    c.onTerminateAction?.Invoke();
                }
            }
            activeProcess.Clear();

        }

        private IEnumerator RunningProcess(CommandProcess process)
        {

            yield return WaitingProcessToCompelete(process.command, process.args);

            if (ownsOperations) Retire(process, CoroutineWrapper.Ending.Completed);
            else KillProcess(process);
        }

        public void KillProcess(CommandProcess cmd)
        {
            if (ownsOperations)
            {
                Retire(cmd, CoroutineWrapper.Ending.FastForward);
                return;
            }
            activeProcess.Remove(cmd);

            if(cmd != null && !cmd.runningProcess.isDone)
            {
                cmd.runningProcess.Stop();
            }

            cmd.onTerminateAction?.Invoke();
        }

        private IEnumerator WaitingProcessToCompelete(Delegate command, string[] args)
        {
            if (command is Action)
            {
                command.DynamicInvoke();
            }
            else if (command is Action<string>)
            {
                command.DynamicInvoke(args.Length == 0? string.Empty:args[0]);
            }
            else if (command is Action<string[]>)
            {
                command.DynamicInvoke((object)args);
            }
            else if (command is Func<IEnumerator>)
            {
                yield return ((Func<IEnumerator>)command)();

            }
            else if (command is Func<string, IEnumerator>)
            {
                yield return ((Func<string, IEnumerator>)command)(args.Length == 0? string.Empty:args[0]);

            }
            else if (command is Func<string[], IEnumerator>)
            {
                yield return ((Func<string[], IEnumerator>)command)(args);
            }


        }

        public void AddTerminationActionToCurrentProcess(UnityAction action)
        {
            CommandProcess process = topProcess;

            if(process == null)
            {
                return;
            }

            if (ownsOperations && !activeProcess.Contains(process)) return;
            if (!ownsOperations || process.onTerminateAction == null) process.onTerminateAction = new UnityEvent();
            process.onTerminateAction.AddListener(action);

        }

        public CommandDatabase CreateSubDataBase(string name) => database.CreateScope(name);
    }
}
