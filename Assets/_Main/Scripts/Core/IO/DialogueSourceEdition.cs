#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DIALOGUE
{
    // Byte-preserving observation for tools and an explicit, closed set of execution inputs.
    // No resource resolution, mutable session state or guessing from locale or extension.
    public sealed class DialogueSourceEdition
    {
        // Request identity is descriptive only. Resolve every span against both
        // reviewed documents before accepting any proposed edit.
        public readonly struct EditionId
        {
            public readonly string ResourceKey, Locale, Policy, RawVersion, TextVersion, ExecutionVersion;
            public EditionId(DialogueSourceEdition source)
            {
                if (source == null) throw new ArgumentNullException(nameof(source));
                ResourceKey = source.ResourceKey;
                Locale = source.Locale;
                Policy = source.Policy;
                RawVersion = source.RawVersion;
                TextVersion = source.TextVersion;
                ExecutionVersion = source.ExecutionVersion;
            }

            internal bool Matches(DialogueSourceEdition source) =>
                source != null && ResourceKey == source.ResourceKey && Locale == source.Locale &&
                Policy == source.Policy && RawVersion == source.RawVersion && TextVersion == source.TextVersion &&
                ExecutionVersion == source.ExecutionVersion;
        }

        public readonly struct FieldId
        {
            public readonly EditionId Edition;
            public readonly string Owner, Role;
            public readonly int Ordinal;
            public FieldId(EditionId edition, string owner, string role, int ordinal)
            {
                Edition = edition;
                Owner = owner;
                Role = role;
                Ordinal = ordinal;
            }
        }

        public readonly struct Field
        {
            public readonly FieldId Id;
            public readonly int Line, Segment, Start, Length;
            public readonly string Original, Route, Protection;

            internal readonly DialogueSegmentMap Binding;
            internal bool Same(Field other) => Id.Equals(other.Id) && Line == other.Line &&
                Segment == other.Segment && Start == other.Start && Length == other.Length &&
                Original == other.Original && Route == other.Route && Protection == other.Protection;

            internal Field(DialogueSegmentMap map, FieldId id, int line, int part, int start, string body, string route, string prefix)
            {
                Binding = map;
                Id = id;
                Line = line;
                Segment = part;
                Start = start;
                Length = body.Length;
                Original = body;
                Route = route;
                Protection = Digest(StrictUtf8.GetBytes("literal-speech/1\n" + route + "\n" + prefix + "\""));
            }
        }

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        public const string Legacy = "unity-text-observed/v1";
        public const string ReviewedUtf8 = "goldfish-utf8/v1";
        public const string Reviewed936 = "goldfish-cp936/v1";

        public string ResourceKey { get; }
        public string Locale { get; }
        public string Policy { get; }
        public string RawVersion { get; }
        public string Text { get; }
        public string TextVersion { get; }
        public string ExecutionVersion { get; }

        private DialogueSourceEdition(string key, string locale, string raw, string policy, string text)
        {
            ResourceKey = key;
            Locale = locale;
            RawVersion = raw;
            Policy = policy;
            Text = text;
            TextVersion = Digest(StrictUtf8.GetBytes(text));
            ExecutionVersion = Digest(StrictUtf8.GetBytes(string.Join("\n", policy, key, locale, raw, TextVersion)));
        }

        // An observation has no playback or mapping authority. Supply the actual Unity view.
        public static DialogueSourceEdition ObserveLegacy(string key, string locale, byte[] bytes, string imported)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(locale) || key.IndexOfAny(new[] { '\r', '\n' }) >= 0 ||
                locale.IndexOfAny(new[] { '\r', '\n' }) >= 0 || bytes == null || imported == null)
                throw new ArgumentException("Incomplete dialogue source.");
            return new DialogueSourceEdition(key, locale, Digest(bytes), Legacy, imported);
        }

        public static DialogueSourceEdition ReadAuthoring(string key, string locale, byte[] bytes, string map)
        {
            if (locale == "zh-Hans" && bytes != null && DialogueSegmentMap.AuthoringVersion(map, key, Digest(bytes)))
                return Decode(key, locale, bytes, Digest(bytes), null);
            return ReadReviewed(key, locale, bytes);
        }
        public static DialogueSourceEdition ReadReviewed(string key, string locale, byte[] bytes)
        {
            // The map binds physical bytes. The second digest independently pins the exact
            // Unicode result where the reviewed codec differs from strict, BOM-free UTF-8.
            (string raw, string decoded) = (key, locale) switch
            {
                ("Dialogue Files/Yuri event DEMO", "zh-Hans") =>
                    ("3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B",
                     null),
                ("Dialogue Files/Yuri event DEMO_eng", "en") =>
                    ("BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13",
                     "B311317CC099DDE837F46A0D9A788942E1C23DB858ACF7037495DBE0102288C5"),
                ("Dialogue Files/Natasha Dream DEMO", "zh-Hans") =>
                    ("3D40C88511DBAB50FEBEA24A519C326121BFCFB8148F2F9BABD6FC5459227111",
                     null),
                ("Dialogue Files/Natasha Dream DEMO_eng", "en") =>
                    ("96FE5D454C269D8834BEA1154EB58DC58FA1164A44858323679689A2B65C3B98",
                     "2E688E9164F5C9F8C903FD024647AA10196EFA47ECFFB635ED476B263E59CD51"),
                ("Dialogue Files/testing/Load2", "zh-Hans") =>
                    ("A777E4319527473D7804C3452336F155C3CCBB113850F99BEC004177ACCA87BE",
                     null),
                ("Dialogue Files/Tsumugi Dream DEMO", "zh-Hans") =>
                    ("1948C1B71EC8D04CAD91618B0987B3E9620DB5E839B89ED1BE64BD28C13F547A",
                     null),
                ("Dialogue Files/Tsumugi Dream DEMO_eng", "en") =>
                    ("37F92DD797DE7A3B05807E4390A8B234B6CD3FEE5E4D4F2A7C7C8E549D42A7FF",
                     "1CE195549B67B03DD095E8CFE8F193899445F85F9E5EA921E658E70486F38CD9"),
                ("Dialogue Files/Honda event DEMO", "zh-Hans") =>
                    ("6614094C90AF41AF5476D7D4D9CB94D925F7034CE991B43C8C8132269615DCFA",
                     null),
                ("Dialogue Files/Honda event DEMO_eng", "en") =>
                    ("793AE7C39CAB2F7F10A6C086FDD8E0353D136E8F78178A4F62A0C9B9075F20B2",
                     "DCE8A7287279D05981E0E1E852BD20ABD445894BAC74C2228BB4CC29036D923B"),
                _ => throw new InvalidDataException("unreviewed-dialogue: " + key + " " + locale)
            };
            return Decode(key, locale, bytes, raw, decoded);
        }

        public sealed class Change
        {
            public readonly string Key, Replacement;
            public readonly Field Origin, Target;
            public Change(string key, Field origin, Field target, string replacement)
            {
                Key = key;
                Origin = origin;
                Target = target;
                Replacement = replacement;
            }
        }

        private static DialogueSourceEdition Decode(string key, string locale, byte[] bytes, string raw, string decoded)
        {
            if (bytes == null || Digest(bytes) != raw)
                throw new InvalidDataException("changed-dialogue: " + key);

            try
            {
                Encoding codec = decoded == null ? StrictUtf8 : Encoding.GetEncoding(936,
                    EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                string text = codec.GetString(bytes);
                byte[] encoded = codec.GetBytes(text);
                if (text.IndexOf('\uFFFD') >= 0 || encoded.Length != bytes.Length ||
                    !new ReadOnlySpan<byte>(bytes).SequenceEqual(encoded))
                    throw new InvalidDataException("lossy-dialogue: " + key);
                var edition = new DialogueSourceEdition(key, locale, raw,
                    decoded == null ? ReviewedUtf8 : Reviewed936, text);
                if (edition.TextVersion != (decoded ?? raw))
                    throw new InvalidDataException("changed-dialogue-text: " + key);
                return edition;
            }
            catch (Exception error) when (error is ArgumentException || error is NotSupportedException)
            {
                throw new InvalidDataException("dialogue-codec: " + key, error);
            }
        }

        internal static string Digest(byte[] bytes)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
        }
    }
}
#endif
