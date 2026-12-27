using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace COMMANDS
{
    public enum ArgumentKind { Lookup, Direct, Track, UnlessPreviousFound }
    public enum StopEffect { Unknown, NoCallback, ConditionalFinalizer }
    public enum TargetKind { None, FirstActor, ActorList, Receiver }

    public sealed class CommandArgument
    {
        public string Name { get; }
        public Type ValueType { get; }
        public object DefaultValue { get; }
        public string Unit { get; }
        // Null means the handler provides no verified domain constraint.
        public string Range { get; }
        public ArgumentKind Kind { get; }
        public IReadOnlyList<string> Flags { get; }
        public int Index { get; }

        internal CommandArgument(string name, Type type, object fallback, string unit, string range,
            ArgumentKind kind, string[] flags, int index = -1)
        {
            Name = name;
            ValueType = type;
            DefaultValue = fallback;
            Unit = unit;
            Range = range;
            Kind = kind;
            Flags = Array.AsReadOnly((string[])flags.Clone());
            Index = index;
        }
    }

    // These helpers belong beside AddCommand calls. Reuse the handler's exact flag arrays.
    internal sealed class CommandLayout
    {
        internal readonly IReadOnlyList<CommandArgument> Fields;
        internal readonly int Start;
        internal readonly int Minimum;
        internal readonly StopEffect Stop;
        internal readonly TargetKind Targets;

        internal CommandLayout(StopEffect stop, TargetKind targets, int start, int minimum, params CommandArgument[] fields)
        {
            Fields = Array.AsReadOnly(fields);
            Start = start;
            Minimum = minimum;
            Stop = stop;
            Targets = targets;
        }

        internal static CommandArgument Arg<T>(string name, string[] flags, T fallback, string unit = null,
            bool unlessPreviousFound = false, string range = null) =>
            new CommandArgument(name, typeof(T), fallback, unit, typeof(T) == typeof(bool) ? "false | true" : range,
                unlessPreviousFound ? ArgumentKind.UnlessPreviousFound : ArgumentKind.Lookup, flags);

        internal static CommandArgument Direct<T>(string name, T fallback, int index = 0, string unit = null,
            bool track = false) =>
            new CommandArgument(name, track ? typeof(object) : typeof(T), fallback, unit, track ? "Int32 channel | String key" : null,
                track ? ArgumentKind.Track : ArgumentKind.Direct, Array.Empty<string>(), index);
    }

    public sealed class CommandDefinition
    {
        public string Scope { get; }
        public string Name { get; }
        public string Handler { get; }
        public bool RequiresLowercaseWait => Scope == "" && Name == "wait";
        public bool Coroutine { get; }
        public IReadOnlyList<string> Aliases { get; }
        public IReadOnlyList<CommandArgument> Arguments => layout.Fields;
        public StopEffect OnStop => layout.Stop;
        public TargetKind Targets => layout.Targets;
        public int LookupStart => layout.Start;
        public int MinimumInputs => layout.Minimum;
        public bool Opaque { get; }
        private readonly CommandLayout layout;

        internal CommandDefinition(string scope, string name, Delegate handler, CommandLayout binding, string[] aliases)
        {
            Scope = scope;
            Name = name;
            Handler = handler.Method.DeclaringType.FullName + "." + handler.Method.Name;
            Coroutine = handler.Method.ReturnType == typeof(IEnumerator);
            Aliases = Array.AsReadOnly(aliases);
            // A delegate's arity cannot establish an array handler's semantics.
            Opaque = binding == null && !(handler is Action || handler is Func<IEnumerator>);
            layout = binding ?? new CommandLayout(StopEffect.Unknown, TargetKind.None, 0, 0);
        }
    }

    // A snapshot contains no callable delegates or mutable registry references.
    public sealed class CommandCatalog
    {
        public IReadOnlyList<CommandDefinition> Definitions { get; }
        private readonly Dictionary<string, Dictionary<string, CommandDefinition>> scopes = new();

        public static CommandCatalog Create() => new CommandCatalog(CommandManager.Register(new CommandDatabase()));

        internal CommandCatalog(CommandDatabase root)
        {
            var definitions = new List<CommandDefinition>();
            void Add(string scope, CommandDatabase db)
            {
                var names = new Dictionary<string, CommandDefinition>();
                scopes.Add(scope, names);
                foreach (var item in db.Registrations)
                {
                    var aliases = db.Registrations.Where(other => other.Name != item.Name && other.Handler == item.Handler)
                        .Select(other => other.Name).ToArray();
                    var entry = new CommandDefinition(scope, item.Name, item.Handler, item.Layout, aliases);
                    names.Add(item.Key, entry);
                    definitions.Add(entry);
                }
            }

            Add("", root);
            foreach (var pair in root.Scopes) Add(pair.Key, pair.Value);
            Definitions = definitions.AsReadOnly();
        }

        // No catalog construction, command registration or runtime session access.
        public static DIALOGUE.LogicalLines.LogicProjection ProjectLogic(string resourceKey, string locale,
            string rawVersion, string executionVersion, IReadOnlyList<string> lines, int headerLine) =>
            DIALOGUE.LogicalLines.LogicProjection.Read(resourceKey, locale, rawVersion, executionVersion, lines, headerLine);

        public IReadOnlyList<CommandProjection> Project(string resource, int line, string raw) =>
            CommandProjection.Read(this, resource, line, raw);

        public CommandDefinition Find(string scope, string name) =>
            scopes.TryGetValue(scope, out var db) && db.TryGetValue(name.ToLower(), out var result) ? result : null;

        internal CommandDefinition Resolve(string name, out string receiver)
        {
            receiver = null;
            int dot = name.LastIndexOf('.');
            if (dot < 0) return Find("", name);
            string prefix = name.Substring(0, dot);
            string method = name.Substring(dot + 1);
            if (prefix.Length > 0 && scopes.ContainsKey(prefix)) return Find(prefix, method);
            receiver = prefix;
            return Find(CommandManager.DATABASE_CHARACTERS_BASE, method) ??
                   Find(CommandManager.DATABASE_CHARACTERS_SPRITE, method);
        }
    }
}
