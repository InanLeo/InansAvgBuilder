#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DIALOGUE;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace VISUALNOVEL
{
    // Private deterministic in-memory probe only. No disk entry point or legacy format detection.
    internal static class ResumeMemory
    {
        private const int Limit = 1024 * 1024;
        private const int Header = 74; // 64 checksum digits, LF, 8 length digits, LF
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private static string Number(float f) => f.ToString("R", Invariant);
        private static float Single(JToken token) => float.Parse(token.Value<string>(), NumberStyles.Float, Invariant);
        private static string Tag(object value) => value switch
        {
            bool _ => "bool", string _ => "string", int _ => "int", double _ => "double", float _ => "float",
            _ => throw new InvalidDataException("bad-type")
        };

        private static string Value(object value) => value switch
        {
            float f => Number(f),
            double d => d.ToString("R", Invariant),
            _ => Convert.ToString(value, Invariant)
        };

        private static object Variable(string tag, string raw) => tag switch
        {
            "bool" => bool.Parse(raw),
            "string" => raw,
            "int" => int.Parse(raw, NumberStyles.Integer, Invariant),
            "double" => double.Parse(raw, NumberStyles.Float, Invariant),
            "float" => float.Parse(raw, NumberStyles.Float, Invariant),
            _ => throw new InvalidDataException("bad-type")
        };

        private static object Address(ResumeAddress site) => site == null ? null : new
        {
            resource = site.Resource, version = site.Version, locale = site.Locale,
            id = site.Id, row = site.Row, part = site.Part
        };

        private static JObject Boundary(ResumeBoundary b) => JObject.FromObject(new
        {
            current = Address(b.Current), next = Address(b.Next), wait = b.Reason.ToString(),
            stack = b.Stack.Select(f => new { arm = f.Arm.ToString(), option = f.Option, header = f.Header, resume = f.ReturnRow }),
            queue = b.Queue.Select(Address), prompt = b.Prompt, options = b.Options
        });

        private static object Stage(StageState stage)
        {
            if (stage == null) return null;
            var s = stage.Speech;
            return new
            {
                speech = new
                {
                    resource = s.Resource, version = s.Version, locale = s.Locale, row = s.Line, part = s.Part,
                    actor = s.ActorId, speaker = s.Speaker, label = s.Label, prefix = s.Prefix, text = s.Text, speed = Number(s.Speed)
                },
                actors = stage.Actors.Select(a => new
                {
                    id = a.Id, definition = a.Definition, display = a.DisplayName, visible = a.Visible,
                    left = a.FacingLeft, highlight = a.Highlighted, priority = a.Priority, sprites = a.Sprites,
                    position = a.Position is Vector2 p ? new[] { Number(p.x), Number(p.y) } : null,
                    scale = a.Scale is Vector3 v ? new[] { Number(v.x), Number(v.y), Number(v.z) } : null
                }),
                memory = stage.Visuals.Memory, crt = stage.Visuals.Crt,
                panels = stage.Visuals.Panels.Select(p => new
                {
                    name = p.Name,
                    layers = p.Layers.Select(l => new { depth = l.Depth, asset = l.Asset, video = l.Video, audio = l.Audio })
                }),
                tracks = stage.Audio.Tracks.Select(t => new
                {
                    channel = t.Channel, asset = t.Asset, loop = t.Loop, gain = Number(t.Gain), pitch = Number(t.Pitch)
                })
            };
        }

        private static StageActor Actor(JToken a)
        {
            var p = a["position"];
            var v = a["scale"];
            return new StageActor((string)a["id"], (string)a["definition"], (string)a["display"],
                (bool)a["visible"], (bool)a["left"], (bool)a["highlight"], (int)a["priority"],
                p.Type == JTokenType.Null ? (Vector2?)null : new Vector2(Single(p[0]), Single(p[1])),
                v.Type == JTokenType.Null ? (Vector3?)null : new Vector3(Single(v[0]), Single(v[1]), Single(v[2])),
                a["sprites"].Select(t => (string)t).ToArray());
        }

        private static StageState ReadStage(JToken view, DialogueOrigin origin)
        {
            if (view.Type == JTokenType.Null) return null;
            var s = view["speech"];
            if ((string)s["resource"] != origin.ResourceKey || (string)s["locale"] != origin.Locale ||
                (string)s["version"] != origin.Version) throw new InvalidDataException("bad-speech");
            var speech = new StageSpeech(new DialogueSegmentSource(origin, (int)s["row"], (int)s["part"]),
                (string)s["actor"], (string)s["speaker"], (string)s["label"], (string)s["prefix"],
                (string)s["text"], Single(s["speed"]));
            var panels = view["panels"].Select(p => new StagePanel((string)p["name"],
                p["layers"].Select(l => new StageLayer((int)l["depth"], (string)l["asset"],
                    (bool)l["video"], (bool)l["audio"])).ToArray()));
            var tracks = view["tracks"].Select(t => new StageTrack((int)t["channel"], (string)t["asset"],
                (bool)t["loop"], Single(t["gain"]), Single(t["pitch"])));
            return new StageState(view["actors"].Select(Actor), speech,
                new StageVisuals((bool)view["memory"], (bool)view["crt"], panels.ToArray()), new StageAudio(tracks.ToArray()));
        }

        private static string Digest(string payload)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(Utf8.GetBytes(payload))).Replace("-", "");
        }

        internal static string Encode(ResumeCandidate snapshot)
        {
            var payload = JObject.FromObject(new
            {
                schema = ResumeCandidate.Schema,
                boundary = Boundary(snapshot.Boundary),
                variables = snapshot.Variables.Select(p => new { name = p.Key, type = Tag(p.Value), value = Value(p.Value) }),
                stage = Stage(snapshot.Stage)
            }).ToString(Formatting.None);
            if (payload.Length > Limit) throw new InvalidDataException("oversized");
            return Digest(payload) + "\n" + payload.Length.ToString("D8", Invariant) + "\n" + payload;
        }

        // The checksum detects accidental damage only. Revalidate every route, value and asset
        // independently. Canonical equality also rejects undeclared fields, omissions and coercions.
        internal static bool TryPrepare(string envelope, ResumeCatalog catalog, out ResumeCandidate result, out string issue)
        {
            result = null;
            issue = null;
            try
            {
                if (envelope == null || envelope.Length < Header) throw new InvalidDataException("truncated");
                if (envelope.Length > Limit + Header) throw new InvalidDataException("oversized");
                if (envelope[64] != '\n' || envelope[73] != '\n' ||
                    !int.TryParse(envelope.Substring(65, 8), NumberStyles.None, Invariant, out int length))
                    throw new InvalidDataException("corrupt");
                string body = envelope.Substring(Header);
                if (body.Length < length) throw new InvalidDataException("truncated");
                if (body.Length != length) throw new InvalidDataException("corrupt");
                if (Digest(body) != envelope.Substring(0, 64)) throw new InvalidDataException("corrupt");
                using var reader = new JsonTextReader(new StringReader(body)) { MaxDepth = 24, DateParseHandling = DateParseHandling.None };
                var data = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                int schema = (int)data["schema"];
                if (schema > ResumeCandidate.Schema) throw new InvalidDataException("future-schema");
                if (schema != ResumeCandidate.Schema) throw new InvalidDataException("unsupported-schema");
                var observed = data["boundary"];
                var site = observed["current"];
                var rule = catalog.Resolve((string)site["resource"], (string)site["version"],
                    (string)site["locale"], (string)site["id"]);
                var expected = Boundary(rule.Boundary);
                if (!JToken.DeepEquals(observed["stack"], expected["stack"])) throw new InvalidDataException("bad-return");
                if (!JToken.DeepEquals(observed["queue"], expected["queue"])) throw new InvalidDataException("invalid-tail");
                if (!JToken.DeepEquals(observed, expected)) throw new InvalidDataException("bad-wait");

                var variables = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var p in data["variables"])
                    variables.Add((string)p["name"], Variable((string)p["type"], (string)p["value"]));
                var candidate = new ResumeCandidate(rule.Boundary, ReadStage(data["stage"], rule.Origin), variables);
                rule.Validate(candidate);
                if (Encode(candidate) != envelope) throw new InvalidDataException("noncanonical");
                result = candidate;
                return true;
            }
            catch (InvalidDataException error) { issue = error.Message; }
            catch (Exception error) when (error is JsonException || error is FormatException ||
                error is InvalidCastException || error is OverflowException || error is ArgumentException ||
                error is InvalidOperationException || error is NullReferenceException || error is IndexOutOfRangeException)
            {
                issue = "malformed";
            }
            return false;
        }
    }
}
#endif
