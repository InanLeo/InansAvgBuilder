// Test-only boundaries for Tests/CommandRetirement.ps1. Never import into Assets.
// Capture iterators without scheduling frames. Only the natural control drains an Action.
using System;
using System.Collections;

namespace UnityEngine
{
    public sealed class Coroutine
    {
        public IEnumerator Body;
        public bool Stopped;
    }

    public class MonoBehaviour
    {
        public Coroutine LastStarted { get; private set; }

        public Coroutine StartCoroutine(IEnumerator body) => LastStarted = new Coroutine { Body = body };
        public void StopCoroutine(Coroutine handle) => handle.Stopped = true;

        public object gameObject => throw new NotSupportedException();
        public void DestroyImmediate(object target) => throw new NotSupportedException();
    }

    public static class Debug
    {
        public static void LogError(string message) => throw new InvalidOperationException(message);
        public static void LogWarning(string message) => throw new InvalidOperationException(message);
    }
}

namespace UnityEngine.Events
{
    public delegate void UnityAction();

    public sealed class UnityEvent
    {
        private event UnityAction listeners;
        public void AddListener(UnityAction callback) => listeners += callback;
        public void Invoke() => listeners?.Invoke();
    }
}

// CommandManager references these even when dispatching a global command. Fail on any actor access.
namespace CHARACTERS
{
    public class Character
    {
        public enum CharacterType { sprite, spriteSheet, Live2D, Model3D }
    }

    public class CharacterConfigData
    {
        public Character.CharacterType characterType => throw new NotSupportedException();
    }

    public class CharacterManager
    {
        public static CharacterManager instance => throw new NotSupportedException();
        public bool HasCharacter(string name) => throw new NotSupportedException();
        public CharacterConfigData GetCharacterConfig(string name) => throw new NotSupportedException();
    }
}

// The shared catalog depends on the source parser. No live tag or variable expansion in this host.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero => default;
    }
}

public static class TagManager
{
    public static string Inject(string command) => throw new NotSupportedException();
}

public static class VariableStore
{
    public static string REGEX_VARIABLE_IDS => throw new NotSupportedException();
}
