using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SystemSoftware.MacroProcessor;
using SystemSoftware.Resources;
using static System.Net.Mime.MediaTypeNames;

namespace SystemSoftware.Common
{
    public static class Helpers
    {
        public static readonly string[] Symbols = {"%" ,"#", "$", "", "!", "@", "^", "&", "*", "-", "[", "\"", "*", "(", ")", "\\",
            "/", "?", "№", ";", ":", "+", "=", "[", "]", "{", "}", "|", "<", ">", "`", "~", ".", ",", "'", " " };
        public static readonly string[] AssemblerDirectives = { "BYTE", "RESB", "RESW", "WORD" };
        public static readonly string[] MacroGenerationDirectives = { "START", "END", "MACRO", "MEND" };
        public static readonly string[] ConditionDirectives = { Directives.While, Directives.Endw, Directives.If, Directives.Else, Directives.EndIf };
        public static readonly string[] ForbiddenConditionDirectives = { Directives.Aif, Directives.Ago };
        public static readonly string[] VariableDirectives = { Directives.Variable, Directives.Set, Directives.Increment };
        public static readonly string[] Keywords = { "ADD", "SAVER1", "SAVER2", "LOADR1", "JMP" };
        public static readonly string[] AllKeywords = MacroGenerationDirectives.Concat(ConditionDirectives).Concat(ForbiddenConditionDirectives).Concat(VariableDirectives).Concat(Keywords).ToArray();
        public static readonly string RussianLetters = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ";
        public static readonly string[] ComparisonSigns = { "==", ">=", "<=", "!=", ">", "<" };
        public static readonly string CurrentDirectory = new DirectoryInfo(Environment.CurrentDirectory).FullName;

        /// <summary>
        /// Проверка на директивы препроцессора (ассемблера).
        /// </summary>
        /// <param name="operation">Строка для проверки.</param>
        /// <returns>Является ли операция директивой ассемблера.</returns>
        public static bool IsAssemblerDirective(string operation)
        {
            return operation != null && operation.In(AssemblerDirectives);
        }

        /// <summary>
        /// Проверка на директиву макрогенерации.
        /// </summary>
        /// <param name="operation">Строка для проверки.</param>
        /// <returns>Является ли операция директивой макрогенерации.</returns>
        public static bool IsMacrogenerationDirective(string operation)
        {
            return operation != null && operation.In(MacroGenerationDirectives);
        }

        /// <summary>
        /// Проверка на условные директивы.
        /// </summary>
        /// <param name="operation">Операция для проверки.</param>
        /// <returns>Является ли операция условной директивой.</returns>
        public static bool IsConditionDirective(string operation)
        {
            return operation != null && operation.In(ConditionDirectives);
        }

        /// <summary>
        /// Проверка на запрещенную условную директиву.
        /// </summary>
        /// <param name="operation">Операция для проверки.</param>
        /// <returns>Запрещена ли операция.</returns>
        public static bool IsForbiddenConditionDirective(string operation)
        {
            return operation != null && ForbiddenConditionDirectives.Any(e => e.Equals(operation, StringComparison.InvariantCultureIgnoreCase));
        }

        /// <summary>
        /// Проверка на директиву для переменных.
        /// </summary>
        /// <param name="operation">Операция для проверки.</param>
        /// <returns>Является ли операция директивой для переменных.</returns>
        public static bool IsVariableDirective(string operation)
        {
            return operation != null && operation.ToUpper().In(VariableDirectives.Select(x => x.ToUpper()).ToArray());
        }

        /// <summary>
        /// Проверка на метку.
        /// </summary>
        public static bool IsLabel(string label)
        {
            if (!IsOperation(label))
            {
                return false;
            }
            if (AllKeywords.Contains(label))
            {
                return false;
            }
            if (!IsNotRussian(label))
            {
                return false;
            }
            if (VariablesStorage.IsInVariablesStorage(label))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Проверка на операцию.
        /// </summary>
        public static bool IsOperation(string operation)
        {
            if (string.IsNullOrEmpty(operation)) return false;

            // Should not begin with digit
            if (char.IsDigit(operation[0])) return false;

            // Should not contain incorrect symbols like #, $, ...
            if (operation.Any(x => x.ToString().In(Symbols))) return false;

            // Should not be a register
            if (IsRegister(operation)) return false;

            // Should not be a directive
            if (IsAssemblerDirective(operation)) return false;

            return true;
        }

        /// <summary> 
        /// Проверка на ключевое слово.
        /// </summary>
        /// <param name="operation">Операция для проверки.</param>
        /// <returns>Является ли операция ключевым словом.</returns>
        public static bool IsKeyWord(string operation)
        {
            return operation != null && operation.In(Keywords);
        }

        /// <summary> 
        /// Проверка на регистр.
        /// </summary>
        /// <param name="operation">Операция для проверки.</param>
        /// <returns>Является ли операция регистром.</returns>
        public static bool IsRegister(string operation)
        {
            for (int i = 0; i < 16; i++)
            {
                if ("R" + i.ToString() == operation.Trim().ToUpper())
                    return true;
            }
            return false;
        }

        public static bool IsMacroName(string operation)
        {
            for (int i = 0; i < 100; i++)
            {
                if ("M" + i.ToString() == operation.Trim().ToUpper() || "MAC" == operation.Trim().ToUpper() || "M" == operation.Trim().ToUpper() || "MAC" + i.ToString() == operation.Trim().ToUpper())
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Проверка на присутствие русских символов.
        /// </summary>
        public static bool IsNotRussian(string word)
        {
            return !word.Any(x => x.ToString().In(RussianLetters));
        }

        #region Comparison coditions for IF-AIF-WHILE

        /// <summary>
        /// Get condition parts from string like "a > b"
        /// </summary>
        public static void ParseCondition(Macro te, string str, out string first, out string second, out string sign, out string flag1, out string flag2)
        {
            string[] arr;
            first = "";
            second = "";
            sign = "";
            flag1 = "undef"; flag2 = "undef";
            foreach (string sgn in ComparisonSigns)
            {
                if ((arr = str.Split(new string[] { sgn }, StringSplitOptions.None)).Length > 1)
                {
                    first = ResolveComparisonOperand(te, arr[0], out flag1);
                    second = ResolveComparisonOperand(te, arr[1], out flag2);

                    sign = sgn;
                    return;
                }
            }
            throw new CustomException(ProcessorErrorMessages.UndefinedComparisonSign);
        }

        public static void PushConditionArgs(string str, Macro te)
        {
            string first, second;
            string sign;
            string flag1;
            string flag2;
            Helpers.ParseCondition(te, str, out first, out second, out sign, out flag1, out flag2);
            string[] arr;
            List<string> list = new List<string>();
            if ((arr = str.Split(new string[] { sign }, StringSplitOptions.None)).Length == 2)
            {
                if (VariablesStorage.IsInVariablesStorage(arr[0].Trim('$')) && arr[0].StartsWith("$"))
                {
                    list.Add(arr[0].Trim('$'));
                }
                if (VariablesStorage.IsInVariablesStorage(arr[1].Trim('$')) && arr[1].StartsWith("$"))
                {
                    list.Add(arr[1].Trim('$'));
                }
            }
            Dictionary<List<string>, Macro> dict = new Dictionary<List<string>, Macro>();
            dict.Add(list, te);
            VariablesStorage.WhileVar.Push(dict);
        }


        /// <summary> Сравнение
        /// </summary>
        public static bool Compare(CodeEntity current, Macro te)
        {
            string str = current.Operands[0];
            string[] arr;
            string first;
            string second;
            string sign;
            string flag1;
            string flag2;
            ParseCondition(te, str, out first, out second, out sign, out flag1, out flag2);
            arr = str.Split(new string[] { sign }, StringSplitOptions.None);
            if (int.TryParse(first, out int result) && int.TryParse(second, out int result1) && flag1 != "string" && flag2 != "string")
            {
                if (TryGetMacroParameterKey(te, arr[0], out string firstParameterKey))
                {
                    te.TypeDict.Remove(firstParameterKey);
                    te.TypeDict.Add(firstParameterKey, "int");
                }
                if (TryGetMacroParameterKey(te, arr[1], out string secondParameterKey))
                {
                    te.TypeDict.Remove(secondParameterKey);
                    te.TypeDict.Add(secondParameterKey, "int");
                }
                switch (sign)
                {
                    case ">":
                        return int.Parse(first) > int.Parse(second);
                    case "<":
                        return int.Parse(first) < int.Parse(second);
                    case ">=":
                        return int.Parse(first) >= int.Parse(second);
                    case "<=":
                        return int.Parse(first) <= int.Parse(second);
                    case "==":
                        return int.Parse(first) == int.Parse(second);
                    case "!=":
                        return int.Parse(first) != int.Parse(second);
                    default:
                        return false;
                }
            }
            else if (flag1 != "int" && flag2 != "int")
            {
                if (TryGetMacroParameterKey(te, arr[0], out string firstParameterKey))
                {
                    te.TypeDict.Remove(firstParameterKey);
                    te.TypeDict.Add(firstParameterKey, "string");
                }
                if (TryGetMacroParameterKey(te, arr[1], out string secondParameterKey))
                {
                    te.TypeDict.Remove(secondParameterKey);
                    te.TypeDict.Add(secondParameterKey, "string");
                }
                switch (sign)
                {
                    case "==":
                        return first == second;
                    case "!=":
                        return first != second;
                    default:
                        return false;
                }
            }
            else
            {
                throw new Exception($"Ошибка сравнения операндов IF/AIF. Строка: {current.SourceString}. Макрос: {te.Name}");
            }
        }

        private static string ResolveComparisonOperand(Macro macro, string operand, out string flag)
        {
            flag = "undef";
            string normalizedOperand = operand.Trim();
            string name = normalizedOperand.Trim('$');

            if (VariablesStorage.IsInVariablesStorage(name))
            {
                Variable variable = VariablesStorage.Find(name);
                if (variable.Value == null)
                {
                    throw new CustomException($"{ProcessorErrorMessages.EmptyVariableInComparison} ({operand})");
                }

                return variable.Value.ToString();
            }

            if (TryGetMacroParameterKey(macro, normalizedOperand, out string parameterKey))
            {
                macro.TypeDict.TryGetValue(parameterKey, out flag);
                flag = flag ?? "undef";
                return macro.Dict[parameterKey];
            }

            return normalizedOperand;
        }

        private static bool TryGetMacroParameterKey(Macro macro, string operand, out string parameterKey)
        {
            parameterKey = null;
            if (macro == null || string.IsNullOrEmpty(operand))
            {
                return false;
            }

            string parameterName = operand.Trim().Trim('$');
            if (macro.Dict.ContainsKey(parameterName))
            {
                parameterKey = parameterName;
                return true;
            }

            string scopedParameterName = parameterName + "_" + macro.Name;
            if (macro.Dict.ContainsKey(scopedParameterName))
            {
                parameterKey = scopedParameterName;
                return true;
            }

            return false;
        }

        #endregion

        /// <summary>
        /// Проверка на совпадение имен.
        /// </summary>
        /// <param name="name">Имя для проверки.</param>
        public static void CheckNames(string name)
        {
            List<string> list = new List<string>();
            foreach (Variable glob in VariablesStorage.Entities)
            {
                list.Add(glob.Name);
            }
            foreach (Macro te in MacrosStorage.Entities)
            {
                list.Add(te.Name);
            }
            foreach (var p in MacrosStorage.Entities.SelectMany(e => e.Parameters))
            {
                list.Add(p.Name);
            }
            if (list.Contains(name))
            {
                throw new CustomException($"{ProcessorErrorMessages.NameIsAleradyUsed} ({name})");
            }
        }

        public static CodeEntity Print(CodeEntity str)
        {
            CodeEntity newStr = str.Clone() as CodeEntity;
            for (int j = 0; j < newStr.Operands.Count; j++)
            {
                if (VariablesStorage.IsInVariablesStorage(newStr.Operands[j].Trim('$')) && newStr.Operands[j].StartsWith("$"))
                {
                    if (VariablesStorage.Find(newStr.Operands[j].Trim('$')).Value.Count() >= 1)
                        newStr.Operands[j] = VariablesStorage.Find(newStr.Operands[j].Trim('$')).Value;
                    else
                        throw new CustomException($"{ProcessorErrorMessages.NullVariable} ({newStr.Operands[j]})");
                }
            }
            return newStr;
        }

        /// <summary>
        /// Записать сообщение в консоль с разделителями в виде новой строки.
        /// </summary>
        /// <param name="message">Строка, которою надо записать в консоль.</param>
        public static void WriteInConsole(string message)
        {
            Console.WriteLine($"{Environment.NewLine}{message}{Environment.NewLine}");
        }
    }

    public class CustomException : Exception
    {
        public CustomException(string message)
            : base(message)
        {
        }
    }
}
