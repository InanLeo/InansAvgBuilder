using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DIALOGUE.LogicalLines
{
    public enum LogicKind { Unsupported, Choice, Condition, Assignment, Input }
    public enum LogicRole { Prompt, Label, Left, Operator, Right, Target, Value, Expression, Reference }
    public enum LogicValue { Unknown, Integer, Boolean, String, Variable, Operator, Opaque }
    public enum LogicUse { None, Read, Write, ReadWrite, Lexical }
    public enum LogicBranch { Choice, If, Else }

    // Coordinates are physical, one based and measured in UTF-16 code units. Raw includes
    // literal quotes and ! on variables, but excludes prompt quotes and the option marker.
    public sealed class LogicField
    {
        public int Line { get; }
        public int Column { get; }
        public int Length => Raw.Length;
        public string Raw { get; }
        public LogicRole Role { get; }
        public LogicValue Kind { get; }
        public string Diagnostic { get; }
        public bool Writable => Diagnostic == null;
        public IReadOnlyList<string> AllowedOperators { get; }
        public LogicUse Use { get; }
        public string Database { get; }
        public string Key { get; }
        public bool Unresolved => Use != LogicUse.None && Use != LogicUse.Write;
        // A lexical literal type on a plain assignment is evidence about the value written,
        // never a claim that a runtime database exists or has this type.
        public LogicValue AssignedType { get; }

        internal LogicField(int index, int offset, string raw, LogicRole role, LogicValue kind,
            string diagnostic = null, IEnumerable<string> operators = null, LogicUse use = LogicUse.None,
            LogicValue assigned = LogicValue.Unknown)
        {
            Line = index + 1;
            Column = offset + 1;
            Raw = raw;
            Role = role;
            Kind = kind;
            Diagnostic = diagnostic;
            AllowedOperators = Array.AsReadOnly(operators?.ToArray() ?? Array.Empty<string>());
            Use = use;
            AssignedType = assigned;
            if (kind != LogicValue.Variable) return;
            var parts = raw.TrimStart('!', VariableStore.VARIABLE_ID).Split(VariableStore.DATABASE_VARIABEL_RELATIONAL_ID);
            Database = parts.Length == 1 ? VariableStore.DEFAULT_DATABASE_NAME : parts[0];
            Key = parts[parts.Length - 1];
        }
    }

    public sealed class LogicArm
    {
        public LogicBranch Branch { get; }
        public int Index { get; } // Zero based, in author order.
        public int? MarkerLine { get; } // Null for the implicit fall-through of an if without else.
        public LogicField Label { get; }
        public IReadOnlyList<int> Lines { get; }

        internal LogicArm(LogicBranch branch, int index, int? marker, LogicField label, IEnumerable<int> body)
        {
            Branch = branch;
            Index = index;
            MarkerLine = marker + 1;
            Label = label;
            Lines = Array.AsReadOnly(body.Select(i => i + 1).ToArray());
        }
    }

    public readonly struct LogicAddress
    {
        public readonly int HeaderLine;
        public readonly LogicBranch Branch;
        public readonly int Index;
        public readonly int? ReturnLine;

        internal LogicAddress(int header, LogicArm arm, int? resume)
        {
            HeaderLine = header;
            Branch = arm.Branch;
            Index = arm.Index;
            ReturnLine = resume;
        }
    }

    // Source only. This never constructs a conversation, registers handlers, resolves tags
    // or consults the session. The caller owns the decoded document and edition identity.
    public sealed partial class LogicProjection
    {
        private readonly string[] source;
        private readonly List<LogicField> fields = new();
        private readonly List<LogicArm> arms = new();
        public string ResourceKey { get; }
        public string Locale { get; }
        public string RawVersion { get; }
        public string ExecutionVersion { get; }
        public int HeaderLine { get; }
        public LogicKind Kind { get; private set; }
        public string Diagnostic { get; private set; }
        public IReadOnlyList<LogicField> Fields { get; }
        public IReadOnlyList<LogicArm> Arms { get; }
        public IReadOnlyList<LogicAddress> Parents { get; private set; } = Array.Empty<LogicAddress>();
        public int? AfterBlockLine { get; private set; }
        public int? ReturnLine { get; private set; }
        public int? NextNonBlankLine { get; private set; }

        private LogicProjection(string resourceKey, string locale, string raw, string execution, string[] lines, int header)
        {
            ResourceKey = resourceKey;
            Locale = locale;
            RawVersion = raw;
            ExecutionVersion = execution;
            HeaderLine = header;
            source = lines;
            Fields = fields.AsReadOnly();
            Arms = arms.AsReadOnly();
        }

        private static bool Version(string value) => value != null && Regex.IsMatch(value, @"\A[0-9A-Fa-f]{64}\z");
        private static readonly char[] Separators = { '\n', '\r', '\0', '\u0085', '\u2028', '\u2029' };
        private static bool SingleLine(string value) => value != null && value.IndexOfAny(Separators) < 0;

        internal static LogicProjection Read(string resourceKey, string locale, string raw, string execution,
            IReadOnlyList<string> lines, int header)
        {
            var snapshot = lines?.ToArray() ?? Array.Empty<string>();
            var result = new LogicProjection(resourceKey, locale, raw, execution, snapshot, header);
            if (string.IsNullOrWhiteSpace(resourceKey) || string.IsNullOrWhiteSpace(locale) ||
                !SingleLine(resourceKey) || !SingleLine(locale) || !Version(raw) || !Version(execution))
                return result.Refuse("source-identity");
            if (header < 1 || header > snapshot.Length || snapshot.Any(row => !SingleLine(row)))
                return result.Refuse("physical-lines");
            string problem = result.Visit(0, snapshot.Length, null, null, new List<LogicAddress>());
            if (problem != null) return result.Refuse(problem);
            if (result.Kind == LogicKind.Unsupported) return result.Refuse("unsupported-header");
            return result;
        }

        private LogicProjection Refuse(string reason)
        {
            Diagnostic = reason;
            fields.Clear();
            arms.Clear();
            Parents = Array.Empty<LogicAddress>();
            AfterBlockLine = ReturnLine = NextNonBlankLine = null;
            if (HeaderLine >= 1 && HeaderLine <= source.Length && SingleLine(source[HeaderLine - 1]))
                Opaque(0, source[HeaderLine - 1], reason);
            return this;
        }

        // Return just the changed physical row. The caller keeps all original line endings,
        // encoding and unchanged bytes. Recheck against a fresh projection of the current draft.
        public bool TryRewrite(LogicField field, string replacement, LogicProjection current,
            out string updatedLine, out string diagnostic)
        {
            updatedLine = null;
            diagnostic = "stale-source";
            if (current == null || current.HeaderLine != HeaderLine || current.ResourceKey != ResourceKey ||
                current.Locale != Locale || current.RawVersion != RawVersion || current.ExecutionVersion != ExecutionVersion ||
                !source.SequenceEqual(current.source)) return false;
            diagnostic = "locked-field";
            int index = fields.IndexOf(field);
            if (index < 0 || !field.Writable || Diagnostic != null || current.Diagnostic != null) return false;
            diagnostic = "invalid-replacement";
            if (!SingleLine(replacement) || string.IsNullOrWhiteSpace(replacement) ||
                replacement.Any(char.IsControl) || replacement.Contains('\uFFFD') ||
                (field.Kind == LogicValue.Operator && !field.AllowedOperators.Contains(replacement))) return false;
            try { new UTF8Encoding(false, true).GetByteCount(replacement); }
            catch (EncoderFallbackException) { return false; }

            string[] edited = (string[])source.Clone();
            string row = edited[field.Line - 1];
            edited[field.Line - 1] = row.Remove(field.Column - 1, field.Length).Insert(field.Column - 1, replacement);
            var after = Read(ResourceKey, Locale, RawVersion, ExecutionVersion, edited, HeaderLine);
            diagnostic = "projection-drift";
            if (after.Diagnostic != null || Kind != after.Kind || !Parents.SequenceEqual(after.Parents) ||
                ReturnLine != after.ReturnLine || AfterBlockLine != after.AfterBlockLine ||
                NextNonBlankLine != after.NextNonBlankLine || arms.Count != after.arms.Count ||
                fields.Count != after.fields.Count) return false;
            for (int i = 0; i < arms.Count; i++)
            {
                var a = arms[i];
                var b = after.arms[i];
                if (a.MarkerLine != b.MarkerLine || a.Branch != b.Branch || a.Index != b.Index ||
                    !a.Lines.SequenceEqual(b.Lines)) return false;
            }
            for (int i = 0; i < fields.Count; i++)
            {
                var a = fields[i];
                var b = after.fields[i];
                int shift = a.Line == field.Line && a.Column > field.Column ? replacement.Length - field.Length : 0;
                if (a.Line != b.Line || a.Column + shift != b.Column || a.Role != b.Role ||
                    a.Kind != b.Kind || a.Diagnostic != b.Diagnostic || a.Use != b.Use ||
                    b.Raw != (i == index ? replacement : a.Raw)) return false;
            }
            updatedLine = edited[field.Line - 1];
            diagnostic = null;
            return true;
        }
    }
}
