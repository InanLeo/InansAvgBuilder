using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DIALOGUE.LogicalLines
{
    public interface ILogicalLine
    {
        // Property to get the keyword associated with the logical line.
        // 获取与逻辑行关联的关键字的属性。
        string keyword { get; }

        // Method to determine if the given DialogueLine matches this logical line based on the keyword.
        // 根据关键字判断给定的DialogueLine是否与此逻辑行匹配的方法。
        bool Matches(DialogueLine line);

        // Method to execute the logic associated with this line, returning an IEnumerator for coroutine support.
        // 执行与此行关联的逻辑的方法，返回一个IEnumerator以支持协程。
        IEnumerator Execute(DialogueLine line);
    }
}
