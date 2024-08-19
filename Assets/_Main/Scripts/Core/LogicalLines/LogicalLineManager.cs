using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Reflection;
using System.Linq;

namespace DIALOGUE.LogicalLines
{
    public class LogicalLineManager
    {
        
        private DialogueSystem dialogueSystem => DialogueSystem.instance;

        
        private List<ILogicalLine> logicalLines = new List<ILogicalLine>();

        
        public LogicalLineManager() => LoadLogicalLines();

        
        private void LoadLogicalLines()
        {
            
            Assembly assembly = Assembly.GetExecutingAssembly();
            // Step 1: Get the current assembly where this code is executing.
            // 第一步：获取当前执行此代码的程序集。
            
            Type[] lineTypes = assembly.GetTypes()
                                       .Where(t => typeof(ILogicalLine).IsAssignableFrom(t) && !t.IsInterface)
                                       .ToArray();
            // Step 2: Retrieve all types in the assembly that implement the ILogicalLine interface and are not interfaces themselves.
            // 第二步：检索程序集中的所有类型，这些类型实现了ILogicalLine接口，但它们本身不是接口。
            // - typeof(ILogicalLine).IsAssignableFrom(t): Checks if the type t can be assigned to a variable of type ILogicalLine, meaning it implements the interface.
            // - !t.IsInterface: Ensures the type is a class and not an interface.
            
            foreach (Type lineType in lineTypes)
            {
                
                ILogicalLine line = (ILogicalLine)Activator.CreateInstance(lineType);
                // Step 4: Create an instance of the type using Activator.CreateInstance.
                // 第四步：使用Activator.CreateInstance创建类型的实例。
                // - Activator.CreateInstance(lineType): Dynamically creates an object of the specified type.
                
                logicalLines.Add(line);
            }
        }

        // Tries to match a given DialogueLine with a logic execution, returning true if a match is found.
        // 尝试将给定的DialogueLine与逻辑执行匹配，如果找到匹配，则返回true。
        public bool TryGetLogic(DialogueLine line, out Coroutine logic)
        {
            // Iterate through each logical line in the list.
            // 遍历列表中的每个逻辑行。
            foreach (var logicalLine in logicalLines)
            {
                // Check if the current logical line matches the provided DialogueLine.
                // 检查当前逻辑行是否与提供的DialogueLine匹配。
                if (logicalLine.Matches(line))
                {
                    // Start the corresponding logic as a coroutine in the DialogueSystem.
                    // 在DialogueSystem中将相应的逻辑作为协程启动。
                    logic = dialogueSystem.StartCoroutine(logicalLine.Execute(line));
                    return true; // Return true if a matching logic is found.
                    // 如果找到匹配的逻辑，则返回true。
                }
            }

            // If no matching logic is found, set logic to null and return false.
            // 如果未找到匹配的逻辑，则将logic设置为null并返回false。
            logic = null;
            return false;
            // 返回false。
        }
    }
}
