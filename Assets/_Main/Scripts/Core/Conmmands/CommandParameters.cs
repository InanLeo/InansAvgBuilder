using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace COMMANDS
{
    public class CommandParameters
    {
        private const char PARAMETER_IDENTIFIER = '-';  // 参数标识符，常量，值为'-'
        private Dictionary<string, string> parameters = new Dictionary<string, string>();  // 存储参数的字典
        private List<string> unlabelParameters = new List<string>();

        // 构造函数，接受一个字符串数组
        public CommandParameters(string[] parameterArray, int StartingIndex = 0)
        {
            for (int i = StartingIndex; i < parameterArray.Length; i++)
            {
                // 如果当前字符串以参数标识符开头
                if (parameterArray[i].StartsWith(PARAMETER_IDENTIFIER) && !float.TryParse(parameterArray[i], out _))
                {
                    string pName = parameterArray[i];  // 参数名称
                    string pValue = "";  // 参数值，初始为空字符串

                    

                    // 检查下一个字符串是否存在且不以参数标识符开头
                    if (i + 1 < parameterArray.Length && !parameterArray[i + 1].StartsWith(PARAMETER_IDENTIFIER))
                    {
                        pValue = parameterArray[i + 1];  // 如果是，设置参数值为下一个字符串
                        i++;  // 跳过下一个字符串
                    }

                    // 将参数名称和值添加到字典中
                    parameters.Add(pName, pValue);
                    //Debug.Log($"name is '{pName}' value is {pValue}");
                }
                else
                {
                    unlabelParameters.Add(parameterArray[i]);
                }
            }
        }

        // 尝试获取单个参数值的方法
        public bool TryGetValue<T>(string parameterName, out T value, T defaultValue = default(T)) => TryGetValue(new string[] { parameterName }, out value, defaultValue);

        // 尝试获取多个参数值的方法
        public bool TryGetValue<T>(string[] parameterNames, out T value, T defaultValue = default(T))
        {
            foreach (string parameterName in parameterNames)
            {
                if (parameters.TryGetValue(parameterName, out string parameterValue))
                {
                    if (TryCastParameter(parameterValue, out value))
                    {
                        return true;
                    }
                }
            }

            //if we reach here, no match was found in the indentified parameters so search unlabled ones if present
            foreach (string parameterName in unlabelParameters)
            {
                if (TryCastParameter(parameterName, out value))
                {
                    unlabelParameters.Remove(parameterName);
                    return true;
                }
            }
            value = defaultValue;
            return false;
        }

        // 尝试将字符串参数值转换为指定类型的方法
        public bool TryCastParameter<T>(string parameterValue, out T value)
        {
            if (typeof(T) == typeof(bool))
            {
                if (bool.TryParse(parameterValue, out bool boolValue))
                {
                    value = (T)(object)boolValue;
                    return true;
                }
            }
            else if (typeof(T) == typeof(int))
            {
                if (int.TryParse(parameterValue, out int intValue))
                {
                    value = (T)(object)intValue;
                    return true;
                }
            }
            else if (typeof(T) == typeof(float))
            {
                if (float.TryParse(parameterValue, out float floatValue))
                {
                    value = (T)(object)floatValue;
                    return true;
                }
            }
            else if (typeof(T) == typeof(string))
            {
                value = (T)(object)parameterValue;
                return true;
            }

            value = default(T);
            return false;
        }
    }
}
