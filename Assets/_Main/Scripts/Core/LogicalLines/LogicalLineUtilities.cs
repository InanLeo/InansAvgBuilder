using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DIALOGUE.LogicalLines
{
    public static class LogicalLineUtilities
    {
        public static class Encapsulation
        {
            public struct EncapsulatedData
            {
                public List<string> lines;
                internal List<int> parentIndices;
                public int startingIndex;
                public int endingIndex;

                public bool isNull => lines == null || lines.Count == 0;
   
                    
                
            }

            private const char ENCAPSULATION_START = '{';
            private const char ENCAPSULATION_END = '}';

            public static EncapsulatedData RipEncapsulationData(Conversation conversation, int startingIndex, bool ripHeaderAndEcapsulators = false, int parentStartingIndex = 0)
            {
                
                return ReadBlock(conversation.GetLines(), startingIndex, ripHeaderAndEcapsulators,
                    parentStartingIndex, conversation.Origin != null);
            }

            internal static EncapsulatedData ReadBlock(IReadOnlyList<string> lines, int startingIndex,
                bool ripHeaderAndEcapsulators, int parentStartingIndex = 0, bool recordIndices = true)
            {
                int encapsulationDepth = 0;

                EncapsulatedData data = new EncapsulatedData { lines = new List<string>(),startingIndex = (startingIndex + parentStartingIndex), endingIndex = 0 };

                // Keep actual parent indices even when nested delimiters are filtered out.
                if (recordIndices) data.parentIndices = new List<int>();
                for (int i = startingIndex; i < lines.Count; i++)
                {
                    string line = lines[i];

                    if (ripHeaderAndEcapsulators || (encapsulationDepth > 0 && (encapsulationDepth > 1 || !IsEncapsulationEnd(line))))
                    {
                        data.lines.Add(line);
                        data.parentIndices?.Add(i);
                    }
                   

                    if (IsEncapsulationStart(line))
                    {
                        encapsulationDepth++;
                        continue;
                    }
                    if (IsEncapsulationEnd(line))
                    {
                        encapsulationDepth--;
                        if (encapsulationDepth == 0)
                        {
                            data.endingIndex = (i + parentStartingIndex);
                            break;
                        }
                    }
                }

                return data;
            }
            public static bool IsEncapsulationStart(string line) => line.Trim().StartsWith(ENCAPSULATION_START);
            public static bool IsEncapsulationEnd(string line) => line.Trim().StartsWith(ENCAPSULATION_END);
        }

        public static class Expression
        {
            public static HashSet<string> OPEATORS = new HashSet<string>(){"-","-+","+=","+","/","/=","*=","*","="};
            public static readonly string REGEX_ARITHMATIC = @"([-+*/=]=?)"; 
            public static readonly string REGEX_OPERATOR_LINE = @"^\$\w+\s*(=|\+=|-=|\*=|/=|)\s*";
            

            public static object CalculateValue(string[] expressionParts)
            {
                List<string> operandStrings = new List<string>();
                List<string> operatorStrings = new List<string>();
                List<object> operands = new List<object>();

                for (int i = 0; i < expressionParts.Length; i++)
                {
                    string part = expressionParts[i].Trim();

                    if(part == String.Empty)
                        continue;
                    if(OPEATORS.Contains(part))
                        operatorStrings.Add(part);
                    else
                    {
                        operandStrings.Add(part);
                    }
 
                }
                foreach (string operandString in operandStrings)
                {
                    operands.Add(ExtractValue(operandString));
                }

                CalculateValue_DivisionAndMultiplication(operatorStrings, operands);
                CalculateValue_AdditionAndSubtraction(operatorStrings, operands);

                return operands[0];
            }

            private static void CalculateValue_DivisionAndMultiplication(List<string> operatorStrings, List<object> operands)
            {
                for (int i = 0; i < operatorStrings.Count; i++)
                {
                    string operatorString = operatorStrings[i];

                    if (operatorString == "*" || operatorString == "/")
                    {
                        double leftOperand = Convert.ToDouble(operands[i]);
                        double rightOperand = Convert.ToDouble(operands[i + 1]);

                        if(operatorString == "*")
                            operands[i] = leftOperand * rightOperand;
                        else
                        {
                            if (rightOperand == 0)
                            {
                                Debug.LogError("can not divide by 0");
                                return;
                            }
                            operands[i] = leftOperand / rightOperand;
                        }
                        operands.RemoveAt(i + 1);
                        operatorStrings.RemoveAt(i);
                        i--;
                    }

                    
                }
            }

            private static void CalculateValue_AdditionAndSubtraction(List<string> operatorStrings, List<object> operands)
            {
                for (int i = 0; i < operatorStrings.Count; i++)
                {
                    string operatorString = operatorStrings[i];

                    if (operatorString == "+" || operatorString == "-")
                    {
                        double leftOperand = Convert.ToDouble(operands[i]);
                        double rightOperand = Convert.ToDouble(operands[i + 1]);

                        if (operatorString == "+")
                            operands[i] = leftOperand + rightOperand;
                        else
                        {
                           
                            operands[i] = leftOperand - rightOperand;
                        }
                    }

                    operands.RemoveAt(i + 1);
                    operatorStrings.RemoveAt(i);
                    i--;
                }
            }

            private static object ExtractValue(string value)
            {
                bool negate = false;

                if (value.StartsWith('!'))
                {
                    negate = true;
                    value = value.Substring(1);
                }

                if (value.StartsWith(VariableStore.VARIABLE_ID))
                {
                    string variableName = value.TrimStart(VariableStore.VARIABLE_ID);
                    if (!VariableStore.HasVariable(variableName))
                    {
                        Debug.LogError($"Variable {variableName} does not exist");
                        return null;
                    }

                    VariableStore.TryGetValue(variableName, out object val);

                    if (val is bool boolVal && negate)
                    {
                        return !boolVal;
                    }

                    return val;
                }
                else if (value.StartsWith('\"') && value.EndsWith('\"'))
                {
                    value = TagManager.Inject(value,true,true);
                    return value.Trim('"');
                }
                else
                {
                    if (int.TryParse(value, out int intValue))
                    {
                        return intValue;
                    }
                    else if (float.TryParse(value, out float floatValue))
                    {
                        return floatValue;
                    }
                    else if (bool.TryParse(value, out bool boolValue))
                    {
                        return negate ? !boolValue : boolValue;
                    }
                    else
                    {
                        value = TagManager.Inject(value, true, true);
                        return value;
                    }
                }

            }
        }

        public static class Conditions
        {
            public static readonly string REGEX_CONDITIONAL_OPEATORS = @"(==|!=|<=|>=|<|>|&&|\|\|)";
            public static bool EvaluateCondition(string condition)
            {
                condition = TagManager.Inject(condition, injectTags: true, injectVariables: true);

                string[] parts = Regex.Split(condition, REGEX_CONDITIONAL_OPEATORS)
                    .Select(p => p.Trim()).ToArray();

                //除字符串数组中每个元素的前后引号
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("\"") && parts[i].EndsWith("\""))
                    {
                        parts[i] = parts[i].Substring(1, parts[i].Length - 2);
                    }
                }

                if (parts.Length == 1)
                {
                    if (bool.TryParse(parts[0], out bool result))
                        return result;
                    else
                    {
                        Debug.LogError($"Could not parse condition : {condition}");
                        return false;
                    }
                }
                else if (parts.Length == 3)
                {
                    return EvaluateExpression(parts[0], parts[1], parts[2]);
                }
                else
                {
                    Debug.LogError($"unsupported condition format: {condition}");
                    return false;
                }
                
            }

            private delegate bool OperatorFunc<T>(T left, T right);

            private static Dictionary<string, OperatorFunc<bool>> boolOperators = new Dictionary<string, OperatorFunc<bool>>()
            {
                {"&&",(left,right) =>left && right},
                {"||",(left,right)=>left || right  },
                {"==",(left,right)=>left == right  },
                {"!=",(left,right)=>left != right  },
            };

            private static Dictionary<string, OperatorFunc<float>> floatOperators = new Dictionary<string, OperatorFunc<float>>()
            {
                {"==",(left,right) =>left == right},
                {"!=",(left,right)=>left != right  },
                {">",(left,right)=>left > right  },
                {">=",(left,right)=>left >= right  },
                {"<",(left,right)=>left < right  },
                {"<=",(left,right)=>left <= right  },
            };

            private static Dictionary<string, OperatorFunc<int>> intOperators = new Dictionary<string, OperatorFunc<int>>()
            {
                {"==",(left,right) =>left == right},
                {"!=",(left,right)=>left != right  },
                {">",(left,right)=>left > right  },
                {">=",(left,right)=>left >= right  },
                {"<",(left,right)=>left < right  },
                {"<=",(left,right)=>left <= right  },
            };

            // Only suggest alternate operators within a comparison domain already required by the syntax.
            internal static IEnumerable<string> OperatorDomain(string op)
            {
                if (op == "==" || op == "!=") return new[] { "==", "!=" };
                if (boolOperators.ContainsKey(op)) return boolOperators.Keys;
                return floatOperators.Keys.Intersect(intOperators.Keys);
            }

            private static bool EvaluateExpression(string left, string op, string right)
            {
                Debug.Log($"Evaluating: {left} {op} {right}");
                if (bool.TryParse(left, out bool leftBool) && bool.TryParse(right, out bool rightBool))
                {
                    if (boolOperators.ContainsKey(op))
                        return boolOperators[op](leftBool, rightBool);
                }

                if (float.TryParse(left, out float leftfloat) && float.TryParse(right, out float rightfloat))
                {
                    if (floatOperators.ContainsKey(op))
                        return floatOperators[op](leftfloat, rightfloat);
                }

                if (int.TryParse(left, out int leftint) && int.TryParse(right, out int rightint))
                {
                    if (intOperators.ContainsKey(op))
                        return intOperators[op](leftint, rightint);
                }

                switch (op)
                {
                    case "==": return left == right;
                    case "!=": return left != right;
                    default: throw new InvalidOperationException($"unsupported opearation : {op}");
                }
            }
        }
    }

   
}