using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DIALOGUE;

namespace COMMANDS
{
    [Flags]
    public enum CommandIssue
    {
        None = 0, Malformed = 1, DiscardedTerminator = 2, Unknown = 4, DuplicateFlag = 8,
        Dynamic = 16, MissingInput = 32, ReceiverUnverified = 64, TargetsUnverified = 128,
        Unsupported = 256, EmptyTargets = 512, InvalidDirect = 1024, UnusedFlag = 2048
    }

    // Columns are one-based UTF-16 offsets in the unmodified physical line.
    public sealed class CommandToken
    {
        public string Raw { get; }
        public string Text { get; }
        public int Column { get; }
        public int Length => Raw.Length;

        internal CommandToken(string raw, string text, int column)
        {
            Raw = raw;
            Text = text;
            Column = column;
        }
    }

    public sealed class ArgumentValue
    {
        public CommandArgument Field { get; }
        public object Value { get; }
        public bool Supplied { get; }
        public CommandToken Flag { get; }
        public CommandToken Source { get; }

        internal ArgumentValue(CommandArgument field, object value, bool supplied, CommandToken source, CommandToken flag = null)
        {
            Field = field;
            Value = value;
            Supplied = supplied;
            Source = source;
            Flag = flag;
        }
    }

    public sealed class CommandProjection
    {
        public string Resource { get; }
        public int Line { get; }
        public int Ordinal { get; }
        public string Raw { get; }
        public int Column { get; }
        public string Name { get; private set; }
        public int NameColumn { get; private set; }
        public CommandToken Receiver { get; private set; }
        public CommandDefinition Definition { get; private set; }
        public bool ExplicitWait { get; private set; }
        public bool Wait => ExplicitWait || Name == "wait";
        public bool StopsLatestProcessOnPrompt => Wait && Definition != null;
        public CommandIssue Issues { get; private set; }
        public IReadOnlyList<CommandToken> Tokens { get; private set; } = Array.Empty<CommandToken>();
        public IReadOnlyList<ArgumentValue> Values { get; private set; } = Array.Empty<ArgumentValue>();
        public IReadOnlyList<CommandToken> UnusedFlags { get; private set; } = Array.Empty<CommandToken>();

        private CommandProjection(string resource, int line, int ordinal, string raw, int column)
        {
            Resource = resource;
            Line = line;
            Ordinal = ordinal;
            Raw = raw;
            Column = column;
        }

        internal static IReadOnlyList<CommandProjection> Read(CommandCatalog catalog, string resource, int line, string raw)
        {
            var result = new List<CommandProjection>();
            string commands = DialogueParser.CommandSource(raw);
            if (string.IsNullOrWhiteSpace(commands)) return result.AsReadOnly();

            // DL_COMMAND_DATA splits even quoted commas. Keep the fragments visible for diagnosis.
            int column = raw.LastIndexOf(commands, StringComparison.Ordinal) + 1;
            foreach (string part in commands.Split(','))
            {
                if (part.Length != 0)
                {
                    var item = new CommandProjection(resource, line, result.Count + 1, part, column);
                    result.Add(item);
                    item.Parse(catalog);
                }
                column += part.Length + 1;
            }
            // The legacy parser constructs the entire line before dispatch. Never present
            // fragments of a broken or session-dependent line as independently bound.
            if (result.Any(x => (x.Issues & (CommandIssue.Malformed | CommandIssue.Dynamic)) != 0))
                foreach (var item in result)
                {
                    item.Issues |= CommandIssue.Unsupported;
                    item.Values = Array.Empty<ArgumentValue>();
                }
            return result.AsReadOnly();
        }

        private void Parse(CommandCatalog catalog)
        {
            int open = Raw.IndexOf('(');
            int end = Raw.Length - 1;
            if (open <= 0 || open >= end)
            {
                Issues = CommandIssue.Malformed;
                return;
            }
            if (Raw[end] != ')') Issues |= CommandIssue.DiscardedTerminator;
            var command = new DL_COMMAND_DATA(Raw).commands[0];
            Name = command.name;
            ExplicitWait = command.waitForCompletionm;
            NameColumn = Column + Raw.LastIndexOf(Name, open, StringComparison.Ordinal);
            if (Name.Length == 0 || !LocateTokens(open + 1, end, command.arguments))
            {
                Issues |= CommandIssue.Malformed;
                return;
            }
            if (Regex.IsMatch(Raw, @"<\w+>") || Regex.IsMatch(Raw, VariableStore.REGEX_VARIABLE_IDS))
            {
                Issues |= CommandIssue.Dynamic;
                return;
            }

            Definition = catalog.Resolve(Name, out string receiver);
            var inputs = Tokens.ToList();
            if (receiver != null)
            {
                Receiver = new CommandToken(receiver, receiver, NameColumn);
                inputs.Insert(0, Receiver);
                Issues |= CommandIssue.ReceiverUnverified;
            }
            if (Definition == null) { Issues |= CommandIssue.Unknown; return; }
            if (Definition.Opaque) { Issues |= CommandIssue.Unsupported; return; }
            if (inputs.Count < Definition.MinimumInputs) { Issues |= CommandIssue.MissingInput; return; }
            if (Definition.Targets == TargetKind.ActorList)
            {
                if (inputs.Count == 0) { Issues |= CommandIssue.EmptyTargets; return; }
                Issues |= CommandIssue.TargetsUnverified;
            }
            Bind(inputs);
        }

        private bool LocateTokens(int start, int end, string[] parsed)
        {
            var tokens = new List<CommandToken>();
            bool quoted = false;
            for (int i = start; i <= end; i++)
            {
                if (i < end && Raw[i] == '"') quoted = !quoted;
                if (i < end && (quoted || Raw[i] != ' ')) continue;
                string raw = Raw.Substring(start, i - start);
                string text = raw.Replace("\"", "");
                if (i < end || text.Length != 0) tokens.Add(new CommandToken(raw, text, Column + start));
                start = i + 1;
            }
            Tokens = tokens.AsReadOnly();
            return !quoted && tokens.Select(t => t.Text).SequenceEqual(parsed);
        }

        private void Bind(List<CommandToken> inputs)
        {
            var values = new List<ArgumentValue>();
            var origins = new CommandParameters.Origins();
            CommandParameters reader = null;
            if (Definition.Arguments.Any(a => a.Flags.Count != 0))
            {
                try
                {
                    reader = new CommandParameters(inputs.Select(t => t.Text).ToArray(), Definition.LookupStart, origins);
                }
                catch (ArgumentException)
                {
                    Issues |= CommandIssue.DuplicateFlag;
                    return;
                }
            }

            foreach (var field in Definition.Arguments)
            {
                if (field.Index >= 0)
                {
                    var token = inputs.ElementAtOrDefault(field.Index);
                    bool supplied = token != null;
                    object value = token?.Text ?? field.DefaultValue;
                    if (field.Kind == ArgumentKind.Track)
                    {
                        if (token?.Text == "") { supplied = false; value = field.DefaultValue; }
                        if (int.TryParse((string)value, out int channel)) value = channel;
                    }
                    else if (field.ValueType == typeof(int))
                    {
                        supplied = int.TryParse(token?.Text, out int number);
                        value = number;
                    }
                    else if (field.ValueType == typeof(float))
                    {
                        supplied = float.TryParse(token?.Text, out float seconds);
                        value = seconds;
                    }
                    if (!supplied && token != null && field.Kind != ArgumentKind.Track)
                        Issues |= CommandIssue.InvalidDirect;
                    values.Add(new ArgumentValue(field, value, supplied, token));
                    continue;
                }
                // SetSprite ignores -i entirely when a speed was supplied.
                if (field.Kind == ArgumentKind.UnlessPreviousFound && values.Last().Supplied) continue;
                if (field.ValueType == typeof(bool)) Lookup<bool>(field);
                else if (field.ValueType == typeof(int)) Lookup<int>(field);
                else if (field.ValueType == typeof(float)) Lookup<float>(field);
                else if (field.ValueType == typeof(string)) Lookup<string>(field);
                else Issues |= CommandIssue.Unsupported;
            }
            Values = values.AsReadOnly();
            UnusedFlags = Array.AsReadOnly(origins.Named.Values.Select(x => inputs[x.Flag])
                .Where(t => values.All(v => v.Flag != t)).OrderBy(t => t.Column).ToArray());
            if (UnusedFlags.Count != 0) Issues |= CommandIssue.UnusedFlag;

            void Lookup<T>(CommandArgument field)
            {
                bool found = reader.TryGetValue(field.Flags.ToArray(), out T value, (T)field.DefaultValue);
                values.Add(new ArgumentValue(field, value, found, found ? inputs[origins.Value] : null,
                    found && origins.Flag >= 0 ? inputs[origins.Flag] : null));
            }
        }
    }
}
