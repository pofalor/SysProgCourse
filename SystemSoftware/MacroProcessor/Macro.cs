using System;
using System.Collections.Generic;
using System.Linq;
using SystemSoftware.Common;
using SystemSoftware.Resources;

namespace SystemSoftware.MacroProcessor
{
    /// <summary>
    /// Класс, описывающий макрос.
    /// </summary>
    public class Macro
    {
        public Dictionary<string, string> Dict { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> TypeDict { get; set; } = new Dictionary<string, string>();

        public Dictionary<string, int> macroLabelsDict { get; set; } = new Dictionary<string, int>();
        /// <summary>
        /// Имя макроса.
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// Тело макроса.
        /// </summary>
        public List<CodeEntity> Body { get; set; } = new List<CodeEntity>();

        /// <summary>
        /// Параметры.
        /// </summary>
        public List<MacroParameter> Parameters { get; set; }

        /// <summary>
        /// Первый ключевой параметр.
        /// </summary>
        public int FirstKeyParameterIdx =>
            Array.IndexOf(Parameters?.ToArray() ?? new MacroParameter[] { }, Parameters?.FirstOrDefault(e => e.Type == MacroParameterTypes.Key));


        /// <summary>
        /// При обработке вложенных макроописаний нобходимы макрос-родитель и макросы-дети.
        /// </summary>
        public Macro ParentMacros { get; set; }

        /// <summary>
        /// При обработке вложенных макроописаний необходимы макросы-дети.
        /// </summary>
        public List<Macro> ChildrenMacros { get; set; } = new List<Macro>();

        /// <summary>
        /// Локальная область видимости макросов.
        /// </summary>
        public List<Macro> LocalTmo { get; set; } = new List<Macro>();

        /// <summary>
        /// При обработке перекрестных ссылок необходим параметр, определяющий макрос, из которого бы вызван данный макрос.
        /// </summary>
        public Macro PreviousMacros { get; set; }

        /// <summary>
        /// Является ли макрос корневым - телом основной программы.
        /// </summary>
        public bool IsRootMacro { get; set; }

        /// <summary>
        /// Количество итераций для того, чтобы считать цикл бесконечным.
        /// </summary>
        public const int INFINITE_LOOP_COUNT = 10000;

        /// <summary>
        /// Количество вызовов этого макроса.
        /// </summary>
        private int _counter { get; set; }

        /// <summary>
        /// Макрогенерация.
        /// </summary>
        /// <param name="source">Тело макроса.</param>
        /// <returns>Результирующий ассемблерный код.</returns>
        public Processor CallMacro(List<CodeEntity> source)
        {
            Processor macroSourceCode = new Processor(source);
            CheckMacros.CheckMacroLabels(this);
            RegisterNestedMacros(macroSourceCode);
            CheckMacros.CheckLocalTmo();
            RewriteLocalLabels(macroSourceCode);
            ExecuteMacroBody(macroSourceCode);
            EnsureUniqueAssemblerLabels(macroSourceCode.AssemblerCode);
            return macroSourceCode;
        }

        private void RegisterNestedMacros(Processor macroSourceCode)
        {
            Macro nestedMacro = null;
            int nestedMacroCount = 0;
            bool shouldFillNestedMacroBody = false;
            HashSet<string> nestedMacroNames = new HashSet<string>();

            foreach (CodeEntity sourceLine in macroSourceCode.SourceCodeLines)
            {
                if (nestedMacroCount == 0)
                {
                    if (sourceLine.Operation != "MACRO")
                    {
                        continue;
                    }

                    if (nestedMacroNames.Contains(sourceLine.Label))
                    {
                        throw new CustomException($"{ProcessorErrorMessages.MacrosAleradyExists} ({sourceLine.Label}): {sourceLine.SourceString}");
                    }
                    nestedMacroNames.Add(sourceLine.Label);

                    nestedMacro = ChildrenMacros.FirstOrDefault(x => x.Name == sourceLine.Label);
                    if (nestedMacro == null)
                    {
                        CheckSourceEntity.CheckMacro(sourceLine, 0);
                        nestedMacro = new Macro()
                        {
                            Name = sourceLine.Label,
                            Parameters = macroSourceCode.MacroParametersParser.Parse(sourceLine.Operands, sourceLine.Label),
                            ParentMacros = this
                        };

                        ChildrenMacros.Add(nestedMacro);
                        MacrosStorage.Entities.Add(nestedMacro);
                        shouldFillNestedMacroBody = true;
                    }
                    else
                    {
                        shouldFillNestedMacroBody = false;
                    }
                    nestedMacroCount = 1;
                    continue;
                }

                if (sourceLine.Operation == "MACRO")
                {
                    if (shouldFillNestedMacroBody)
                    {
                        nestedMacro.Body.Add(sourceLine.Clone() as CodeEntity);
                    }
                    nestedMacroCount++;
                    continue;
                }

                if (sourceLine.Operation == "MEND")
                {
                    nestedMacroCount--;
                    if (nestedMacroCount == 0)
                    {
                        nestedMacro = null;
                        shouldFillNestedMacroBody = false;
                        continue;
                    }
                }

                if (shouldFillNestedMacroBody)
                {
                    nestedMacro.Body.Add(sourceLine.Clone() as CodeEntity);
                }
            }

            if (nestedMacroCount != 0)
            {
                throw new CustomException(ProcessorErrorMessages.IncorrectMacroMendCount);
            }
        }

        private void RewriteLocalLabels(Processor macroSourceCode)
        {
            List<string> localMacroLabels = CollectLocalLabels(macroSourceCode.SourceCodeLines);

            foreach (CodeEntity currentLine in macroSourceCode.SourceCodeLines)
            {
                if (!string.IsNullOrEmpty(currentLine.Label))
                {
                    string labelKey = GetMacroLabelKey(currentLine.Label);
                    if (!MacrosStorage.Root.macroLabelsDict.ContainsKey(labelKey))
                    {
                        MacrosStorage.Root.macroLabelsDict.Add(labelKey, 0);
                    }
                }
            }

            int macroCount = 0;
            foreach (CodeEntity currentLine in macroSourceCode.SourceCodeLines)
            {
                if (!IsTopLevelLine(currentLine, ref macroCount))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(currentLine.Label) && !currentLine.Label.Contains("%"))
                {
                    currentLine.Label = BuildUniqueLabel(currentLine.Label);
                }

                for (int i = 0; i < currentLine.Operands.Count; i++)
                {
                    if (!currentLine.Operands[i].Contains("%") && localMacroLabels.Contains(currentLine.Operands[i]))
                    {
                        currentLine.Operands[i] = BuildUniqueLabel(currentLine.Operands[i]);
                    }
                }
            }

            foreach (string key in MacrosStorage.Root.macroLabelsDict.Keys.ToArray())
            {
                if (key.Split('_')[1].Equals(Name))
                {
                    MacrosStorage.Root.macroLabelsDict[key] += 1;
                }
            }
        }

        private List<string> CollectLocalLabels(List<CodeEntity> sourceLines)
        {
            List<string> localMacroLabels = new List<string>();
            int macroCount = 0;
            foreach (CodeEntity currentLine in sourceLines)
            {
                if (!IsTopLevelLine(currentLine, ref macroCount))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(currentLine.Label))
                {
                    continue;
                }

                string normalizedLabel = currentLine.Label.StartsWith("%")
                    ? currentLine.Label.Remove(0, 1)
                    : currentLine.Label;

                if (currentLine.Label.Contains("%") && currentLine.Label.Contains(":"))
                {
                    throw new CustomException("Невозможно определить тип метки");
                }

                if (!Helpers.IsLabel(normalizedLabel))
                {
                    throw new CustomException($"{ProcessorErrorMessages.IncorrectLabelInMacro} (Метка {currentLine.Label}, макрос {currentLine.SourceString})");
                }

                if (localMacroLabels.Contains(currentLine.Label))
                {
                    throw new CustomException($"{ProcessorErrorMessages.DuplicateLabelInMacro} (Метка {currentLine.Label}, макрос {currentLine.SourceString})");
                }

                localMacroLabels.Add(currentLine.Label);
            }

            return localMacroLabels;
        }

        private void ExecuteMacroBody(Processor macroSourceCode)
        {
            Stack<bool> runStack = new Stack<bool>();
            runStack.Push(true);

            Stack<ConditionalDirective> commandStack = new Stack<ConditionalDirective>();
            Stack<int> whileStack = new Stack<int>();
            int branchJumpCount = 0;
            int nestedMacroCount = 0;

            for (int i = 0; i < macroSourceCode.SourceCodeLines.Count; i++)
            {
                CodeEntity current = macroSourceCode.SourceCodeLines[i].Clone() as CodeEntity;

                if (_counter > INFINITE_LOOP_COUNT)
                {
                    throw new CustomException(ProcessorErrorMessages.InfiniteLoop);
                }

                if (nestedMacroCount > 0)
                {
                    if (current.Operation == "MACRO")
                    {
                        nestedMacroCount++;
                    }
                    else if (current.Operation == "MEND")
                    {
                        nestedMacroCount--;
                    }

                    continue;
                }

                if (current.Operation == "MACRO")
                {
                    nestedMacroCount = 1;
                    continue;
                }

                CheckSourceEntity.CheckForbiddenConditionDirective(current);
                CheckMacros.CheckInner(current, commandStack);

                if (HandleControlDirective(current, runStack, commandStack, whileStack, ref i))
                {
                    continue;
                }

                if (!runStack.Peek())
                {
                    continue;
                }

                if (current.Operation.In("AIF", "AGO"))
                {
                    if (current.Operation == "AIF" && current.Operands.Count != 2)
                    {
                        throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveOperands} {Directives.Aif}");
                    }
                    if (current.Operation == "AIF" && !Helpers.Compare(current, this))
                    {
                        continue;
                    }

                    branchJumpCount++;
                    if (branchJumpCount > INFINITE_LOOP_COUNT)
                    {
                        throw new CustomException(ProcessorErrorMessages.InfiniteLoop);
                    }

                    i = ResolveBranchTarget(macroSourceCode.SourceCodeLines, i, current);
                    continue;
                }

                PrepareCurrentLine(current);
                macroSourceCode.FirstRunStep(current, this);
            }
        }

        private bool HandleControlDirective(
            CodeEntity current,
            Stack<bool> runStack,
            Stack<ConditionalDirective> commandStack,
            Stack<int> whileStack,
            ref int sourceIndex)
        {
            if (current.Operation == "IF")
            {
                CheckMacros.CheckIf(this);
                commandStack.Push(ConditionalDirective.IF);
                runStack.Push(runStack.Peek() && Helpers.Compare(current, this));
                return true;
            }

            if (current.Operation == "ELSE")
            {
                CheckMacros.CheckIf(this);
                commandStack.Pop();
                commandStack.Push(ConditionalDirective.ELSE);
                bool elseFlag = runStack.Pop();
                runStack.Push(runStack.Peek() && !elseFlag);
                return true;
            }

            if (current.Operation == "ENDIF")
            {
                CheckMacros.CheckIf(this);
                commandStack.Pop();
                runStack.Pop();
                return true;
            }

            if (current.Operation == "WHILE")
            {
                CheckMacros.CheckWhile(this);

                if (_counter == INFINITE_LOOP_COUNT)
                {
                    throw new CustomException("Обнаружен бесконечный цикл");
                }

                _counter++;
                if (current.Operands.Count == 1)
                {
                    Helpers.PushConditionArgs(current.Operands[0], this);
                }

                commandStack.Push(ConditionalDirective.WHILE);
                runStack.Push(runStack.Peek() && Helpers.Compare(current, this));
                whileStack.Push(sourceIndex);
                return true;
            }

            if (current.Operation == "ENDW")
            {
                CheckMacros.CheckWhile(this);
                commandStack.Pop();
                int loopStartIndex = whileStack.Pop() - 1;
                if (runStack.Pop())
                {
                    sourceIndex = loopStartIndex;
                }
                return true;
            }

            return false;
        }

        private int ResolveBranchTarget(List<CodeEntity> sourceLines, int currentIndex, CodeEntity current)
        {
            bool isAif = current.Operation == "AIF";
            if ((isAif && current.Operands[1].IndexOf("%") != 0) || (!isAif && current.Operands[0].IndexOf('%') != 0))
            {
                throw new CustomException("Неверное использование директивы AIF/AGO");
            }

            string label = isAif ? current.Operands[1] : current.Operands[0];
            if (TryFindBranchTargetBackward(sourceLines, currentIndex, label, out int targetIndex) ||
                TryFindBranchTargetForward(sourceLines, currentIndex, label, out targetIndex))
            {
                return targetIndex;
            }

            throw new CustomException("Метка " + label + " при директиве " + current.Operation +
                " находится вне зоны видимости или не описана");
        }

        private bool TryFindBranchTargetBackward(List<CodeEntity> sourceLines, int currentIndex, string label, out int targetIndex)
        {
            Stack<bool> agoStack = new Stack<bool>();
            int localMacroCount = 0;

            for (int i = currentIndex; i >= 0; i--)
            {
                if (sourceLines[i].Operation == "MACRO") localMacroCount++;
                if (sourceLines[i].Operation == "MEND") localMacroCount--;
                if (localMacroCount != 0) continue;

                if (sourceLines[i].Operation?.In("WHILE", "IF") == true && agoStack.Count > 0)
                {
                    agoStack.Pop();
                }
                if (sourceLines[i].Operation == "ELSE")
                {
                    if (agoStack.Count > 0)
                    {
                        agoStack.Pop();
                    }
                    agoStack.Push(false);
                }
                if (sourceLines[i].Operation?.In("ENDIF", "ENDW") == true)
                {
                    agoStack.Push(false);
                }
                if (sourceLines[i].Label == label && (agoStack.Count == 0 || agoStack.Peek()))
                {
                    targetIndex = i - 1;
                    return true;
                }
            }

            targetIndex = -1;
            return false;
        }

        private bool TryFindBranchTargetForward(List<CodeEntity> sourceLines, int currentIndex, string label, out int targetIndex)
        {
            Stack<bool> agoStack = new Stack<bool>();
            int localMacroCount = 0;

            for (int i = currentIndex; i < sourceLines.Count; i++)
            {
                if (sourceLines[i].Operation == "MACRO") localMacroCount++;
                if (sourceLines[i].Operation == "MEND") localMacroCount--;
                if (localMacroCount != 0) continue;

                if (sourceLines[i].Operation?.In("WHILE", "IF") == true)
                {
                    agoStack.Push(false);
                }
                if (sourceLines[i].Operation == "ELSE")
                {
                    if (agoStack.Count > 0)
                    {
                        agoStack.Pop();
                    }
                    agoStack.Push(false);
                }
                if (sourceLines[i].Operation?.In("ENDIF", "ENDW") == true && agoStack.Count > 0)
                {
                    agoStack.Pop();
                }
                if (sourceLines[i].Label == label && (agoStack.Count == 0 || agoStack.Peek()))
                {
                    targetIndex = i - 1;
                    return true;
                }
            }

            targetIndex = -1;
            return false;
        }

        private void PrepareCurrentLine(CodeEntity current)
        {
            if (current.Operation == "INC")
            {
                CheckSourceEntity.CheckInc(current, this);
                if (TryGetParameterKey(current.Operands[0], out string incrementParameterKey))
                {
                    if (Int32.TryParse(Dict[incrementParameterKey], out int res5))
                    {
                        string tmp = Convert.ToString(Int32.Parse(Dict[incrementParameterKey]) + 1);
                        Dict.Remove(incrementParameterKey);
                        Dict.Add(incrementParameterKey, tmp);
                    }
                    else
                    {
                        throw new CustomException("Ошибка при INC, невозможно инкрементировать переменную");
                    }
                }
                else if (VariablesStorage.IsInVariablesStorage(current.Operands[0]))
                {
                    if (Int32.TryParse(VariablesStorage.Find(current.Operands[0]).Value, out int res8))
                    {
                        int tmp = Int32.Parse(VariablesStorage.Find(current.Operands[0]).Value) + 1;
                        VariablesStorage.Find(current.Operands[0]).Value = tmp.ToString();
                    }
                    else
                    {
                        throw new CustomException("Ошибка при INC, невозможно инкрементировать переменную");
                    }
                }
            }

            if (current.Operation == "SET")
            {
                CheckSourceEntity.CheckSet(current, this);
                if (TryGetParameterKey(current.Operands[0], out string setParameterKey))
                {
                    if (TryGetParameterValue(current.Operands[1], out string parameterValue))
                    {
                        current.Operands[1] = parameterValue;
                    }
                    if (VariablesStorage.IsInVariablesStorage(current.Operands[1].Trim('$')) && current.Operands[1].StartsWith("$"))
                    {
                        current.Operands[1] = Convert.ToString(VariablesStorage.Find(current.Operands[1].Trim('$')).Value);
                    }
                    Dict.Remove(setParameterKey);
                    Dict.Add(setParameterKey, current.Operands[1]);
                }
            }

            if (current.Operation == "ADD")
            {
                if (current.Operands.Count != 2)
                {
                    throw new CustomException("Неверное количество операндов при ADD");
                }
                if (TryGetParameterValue(current.Operands[0], out string firstOperandValue))
                {
                    current.Operands[0] = firstOperandValue;
                }
                if (TryGetParameterValue(current.Operands[1], out string secondOperandValue))
                {
                    current.Operands[1] = secondOperandValue;
                }
                if (VariablesStorage.IsInVariablesStorage(current.Operands[0].Trim('$')) && current.Operands[0].StartsWith("$"))
                {
                    current.Operands[0] = Convert.ToString(VariablesStorage.Find(current.Operands[0].Trim('$')).Value);
                }
                if (VariablesStorage.IsInVariablesStorage(current.Operands[1].Trim('$')) && current.Operands[1].StartsWith("$"))
                {
                    current.Operands[1] = Convert.ToString(VariablesStorage.Find(current.Operands[1].Trim('$')).Value);
                }
            }

            if (current.Operation == "JMP")
            {
                if (current.Operands.Count != 1)
                {
                    throw new CustomException("Неверное количество операндов при JMP");
                }
                if (TryGetParameterValue(current.Operands[0], out string operandValue))
                {
                    current.Operands[0] = operandValue;
                }
                if (VariablesStorage.IsInVariablesStorage(current.Operands[0].Trim('$')) && current.Operands[0].StartsWith("$"))
                {
                    current.Operands[0] = Convert.ToString(VariablesStorage.Find(current.Operands[0].Trim('$')).Value);
                }
            }

            if (!current.Operation.In("SET", "INC", "ADD", "JMP", "WHILE", "IF", "AIF", "AGO"))
            {
                for (int i = 0; i < current.Operands.Count; i++)
                {
                    string currentOperand = current.Operands[i];
                    if (currentOperand.Contains("="))
                    {
                        string[] t = currentOperand.Split(new string[] { "=" }, StringSplitOptions.None);
                        if (t.Length == 2)
                        {
                            if (TryGetParameterValue(t[1], out string assignmentValue))
                            {
                                t[1] = assignmentValue;
                            }
                            current.Operands[i] = t[0] + "=" + t[1];
                        }
                    }
                    else if (TryGetParameterValue(currentOperand, out string currentOperandValue))
                    {
                        current.Operands[i] = currentOperandValue;
                    }
                }
            }
        }

        private bool TryGetParameterValue(string operand, out string value)
        {
            value = null;
            if (string.IsNullOrEmpty(operand))
            {
                return false;
            }

            string parameterName = operand.Trim().Trim('$');
            return Dict.TryGetValue(parameterName, out value) ||
                Dict.TryGetValue(parameterName + "_" + Name, out value);
        }

        private bool TryGetParameterKey(string operand, out string key)
        {
            key = null;
            if (string.IsNullOrEmpty(operand))
            {
                return false;
            }

            string parameterName = operand.Trim().Trim('$');
            if (Dict.ContainsKey(parameterName))
            {
                key = parameterName;
                return true;
            }

            string scopedParameterName = parameterName + "_" + Name;
            if (Dict.ContainsKey(scopedParameterName))
            {
                key = scopedParameterName;
                return true;
            }

            return false;
        }

        private void EnsureUniqueAssemblerLabels(List<CodeEntity> assemblerCode)
        {
            List<string> markedLabels = new List<string>();
            int macroCount = 0;
            foreach (CodeEntity se in assemblerCode)
            {
                if (!IsTopLevelLine(se, ref macroCount))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(se.Label))
                {
                    if (markedLabels.Contains(se.Label))
                    {
                        throw new CustomException($"{ProcessorErrorMessages.DuplicateLabelInMacro} (Метка {se.Label}, макрос {Name})");
                    }
                    markedLabels.Add(se.Label);
                }
            }
        }

        private bool IsTopLevelLine(CodeEntity currentLine, ref int macroCount)
        {
            if (currentLine.Operation == "MACRO")
            {
                macroCount++;
            }
            else if (currentLine.Operation == "MEND")
            {
                macroCount--;
            }

            return macroCount == 0;
        }

        private string BuildUniqueLabel(string label)
        {
            return label + "_" + Name + "_" + MacrosStorage.Root.macroLabelsDict[GetMacroLabelKey(label)];
        }

        private string GetMacroLabelKey(string label)
        {
            return label + "_" + Name;
        }

        
    }


    public static class CheckMacros
    {
        private static List<CodeEntity> GetTopLevelBody(Macro te)
        {
            List<CodeEntity> result = new List<CodeEntity>();
            int macroCount = 0;
            foreach (CodeEntity se in te.Body)
            {
                if (se.Operation == "MACRO")
                {
                    macroCount++;
                }
                else if (se.Operation == "MEND")
                {
                    macroCount--;
                }
                if (macroCount == 0)
                {
                    result.Add(se.Clone() as CodeEntity);
                }
            }

            return result;
        }

        /// <summary> Проверяет макрос на наличие меток
        /// </summary>
        public static void CheckMacroLabels(Macro te)
        {
            var result = GetTopLevelBody(te);

            // Список меток, которые уже найдены
            var markedLabels = new List<string>();
            foreach (var sourceLine in result)
            {
                if (string.IsNullOrEmpty(sourceLine.Label) || sourceLine.Operation.ToUpper() == "MACRO")
                {
                    continue;
                }

                if (markedLabels.Contains(sourceLine.Label))
                {
                    throw new CustomException($"{ProcessorErrorMessages.DuplicateLabelInMacro} (Метка {sourceLine.Label}, макрос {te.Name})");
                }
                markedLabels.Add(sourceLine.Label);
            }
        }

        /// <summary>
        /// Локальная область видимости макросов. Из parent можно вызвать только макросы localTMO
        /// </summary>
        public static void CheckLocalTmo()
        {
            foreach (Macro te in MacrosStorage.Entities)
            {
                te.LocalTmo.Clear();
                Macro current = te;
                while (current != MacrosStorage.Root)
                {
                    te.LocalTmo.AddRange(current.ChildrenMacros);
                    current = current.ParentMacros;
                }
                te.LocalTmo.AddRange(current.ChildrenMacros);
                te.LocalTmo.Remove(te);
            }
            MacrosStorage.Root.LocalTmo = MacrosStorage.Root.ChildrenMacros;
        }

        /// <summary>
        /// Проверка макроса на WHILE-ENDW
        /// </summary>
        public static void CheckWhile(Macro te)
        {
            int whileCount = 0;
            List<CodeEntity> result = GetTopLevelBody(te);

            //проверка корректности WHILE-ENDW
            try
            {
                foreach (CodeEntity str in result)
                {
                    if (str.Operation == "WHILE")
                    {
                        if (str.Operands.Count != 1)
                        {
                            throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveOperands} {Directives.While} ({str.SourceString})");
                        }
                        if (!string.IsNullOrEmpty(str.Label))
                        {
                            throw new CustomException($"{ProcessorErrorMessages.DirectiveWithLabel_1} {Directives.While} {ProcessorErrorMessages.DirectiveWithLabel_2} ({str.SourceString})");
                        }
                        whileCount++;
                    }
                    else if (str.Operation == "ENDW")
                    {
                        if (str.Operands.Count != 0)
                        {
                            throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveOperands} {Directives.Endw} ({str.SourceString})");
                        }
                        if (!string.IsNullOrEmpty(str.Label))
                        {
                            throw new CustomException($"{ProcessorErrorMessages.DirectiveWithLabel_1} {Directives.Endw} {ProcessorErrorMessages.DirectiveWithLabel_2} ({str.SourceString})");
                        }
                        whileCount--;
                        if (whileCount < 0)
                        {
                            throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveUsage} {Directives.While}-{Directives.Endw}");
                        }
                    }
                    else if ((str.Operation == "MACRO" || str.Operation == "MEND") && whileCount > 0)
                    {
                        throw new CustomException(ProcessorErrorMessages.MacroDefinitionInLoop);
                    }
                    else if (str.Operation == Directives.Variable && whileCount > 0)
                    {
                        throw new CustomException(ProcessorErrorMessages.VariablesInLoop);
                    }
                    else if (!string.IsNullOrEmpty(str.Label) && str.Operation != "MACRO" && whileCount > 0)
                    {
                        throw new CustomException(ProcessorErrorMessages.LabelsInLoop);
                    }
                }

                if (whileCount != 0)
                {
                    throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveUsage} {Directives.While}-{Directives.Endw}");
                }
            }
            catch (CustomException ex)
            {
                throw new CustomException(ex.Message);
            }
            catch (Exception)
            {
                throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveUsage} {Directives.While}-{Directives.Endw}");
            }
        }

        /// <summary>
        /// Проверка макроса на IF-ELSE-ENDIF
        /// </summary>
        /// <param name="body"></param>
        public static void CheckIf(Macro te)
        {
            Stack<bool> stackIfHasElse = new Stack<bool>();
            List<CodeEntity> result = GetTopLevelBody(te);

            //проверка корректности IF-ELSE-ENDIF
            try
            {
                foreach (CodeEntity str in result)
                {
                    if (str.Operation == "IF")
                    {
                        if (str.Operands.Count != 1)
                        {
                            throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveOperands} {Directives.If} ({str.SourceString})");
                        }
                        if (!string.IsNullOrEmpty(str.Label))
                        {
                            throw new CustomException($"{ProcessorErrorMessages.DirectiveWithLabel_1} {Directives.If} {ProcessorErrorMessages.DirectiveWithLabel_2} ({str.SourceString})");
                        }
                        stackIfHasElse.Push(false);
                    }
                    if (str.Operation == "ELSE")
                    {
                        if (str.Operands.Count != 0)
                        {
                            throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveOperands} {Directives.Else} ({str.SourceString})");
                        }
                        if (!string.IsNullOrEmpty(str.Label))
                        {
                            throw new CustomException($"{ProcessorErrorMessages.DirectiveWithLabel_1} {Directives.Else} {ProcessorErrorMessages.DirectiveWithLabel_2} ({str.SourceString})");
                        }
                        if (stackIfHasElse.Peek() == true)
                        {
                            throw new CustomException($"{ProcessorErrorMessages.ExtraBranch} {Directives.Else} ({str.SourceString})");
                        }
                        else
                        {
                            stackIfHasElse.Pop();
                            stackIfHasElse.Push(true);
                        }
                    }
                    if (str.Operation == "ENDIF")
                    {
                        if (str.Operands.Count != 0)
                        {
                            throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveOperands} {Directives.EndIf}");
                        }
                        if (!string.IsNullOrEmpty(str.Label))
                        {
                            throw new CustomException($"{ProcessorErrorMessages.DirectiveWithLabel_1} {Directives.EndIf} {ProcessorErrorMessages.DirectiveWithLabel_2} ({str.SourceString})");
                        }
                        stackIfHasElse.Pop();
                    }
                }

                if (stackIfHasElse.Count > 0)
                {
                    throw new CustomException($"{ProcessorErrorMessages.DirectiveMissed} {Directives.EndIf}");
                }
            }
            catch (CustomException ex)
            {
                throw new CustomException(ex.Message);
            }
            catch (Exception)
            {
                throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveUsage} {Directives.If}-{Directives.EndIf}");
            }
        }

        /// <summary>
        /// Проверка вложенностей
        /// </summary>
        /// <param name="current"></param>
        /// <param name="stack"></param>
        public static void CheckInner(CodeEntity current, Stack<ConditionalDirective> stack)
        {
            if (current.Operation == "IF")
            {
                return;
            }
            if (current.Operation == "ELSE")
            {
                if (stack.Count > 0 && stack.Peek() != ConditionalDirective.IF)
                {
                    throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveUsage} {Directives.Else}");
                }
                return;
            }
            if (current.Operation == "ENDIF")
            {
                if (stack.Count > 0 && stack.Peek() != ConditionalDirective.IF && stack.Peek() != ConditionalDirective.ELSE)
                {
                    throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveUsage} {Directives.EndIf}");
                }
                return;
            }
            if (current.Operation == "WHILE")
            {
                return;
            }
            if (current.Operation == "ENDW")
            {
                if (stack.Count > 0 && stack.Peek() != ConditionalDirective.WHILE)
                {
                    throw new CustomException($"{ProcessorErrorMessages.IncorrectDirectiveUsage} {Directives.Endw}");
                }
                return;
            }
        }
    }
}

