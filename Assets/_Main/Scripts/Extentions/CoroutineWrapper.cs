using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CoroutineWrapper
{
    private MonoBehaviour owner;
    private Coroutine coroutine;

    public bool isDone;

    internal enum Ending { Pending, Completed, FastForward, Cancelled, Failed }
    internal System.Guid OperationId { get; set; }
    internal Ending Result { get; set; }
    internal string Failure { get; set; }
    internal void Attach(Coroutine value) => coroutine = value;


    public CoroutineWrapper(MonoBehaviour owner, Coroutine coroutine)
    {
        this.owner = owner;
        this.coroutine = coroutine;
    }

    public void Stop()
    {
        if (coroutine != null) owner.StopCoroutine(coroutine);
        isDone = true;
    }
}
