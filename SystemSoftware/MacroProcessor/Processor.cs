using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Xml.Linq;
using SystemSoftware.Common;
using SystemSoftware.Resources;

namespace SystemSoftware.MacroProcessor
{
    /// <summary>
    /// Процессор. Обработка макрогенерации.
    /// </summary>
    public class Processor
    {
        public static string ConditionDirectives = "WHILE,ENDW,IF,ELSE,ENDIF";
        /// <summary>
        /// Вложенность макроопределений.
        /// </summary>
        private int _macroCount { get; set; }
        public Dictionary<string, int> macroLabelDict { get; set; } = new Dictionary<string, int>();
        /// <summary>
        /// Название текущего макроопределения.
        /// </summary>
        public string _currentMacroName { get; set; }
        public string _prevMacroName { get; set; }

        /// <summary>
        /// Список строк, подозрительных на макровызов.
        /// </summary>
        private List<CodeEntity> PseudoMacroCalls { get; set; } = new List<CodeEntity>();

        /// <summary>
        /// Список строк исходного кода.
        /// </summary>
        public List<CodeEntity> SourceCodeLines { get; set; }

        /// <summary>
        /// Результаты первого прохода - ассемблерный код.
        /// </summary>
        public List<CodeEntity> AssemblerCode { get; set; } = new List<CodeEntity>();

        /// <summary>
        /// Парсер параметров.
        /// </summary>
        public readonly MacroParametersParser MacroParametersParser;

        public static string cm;

        public Processor(IEnumerable<string> strs)
        {
            //парсим строки в объектное представление
            SourceCodeLines = ParseSourceCode(strs);
            //назначаем родителя для исходных строк
            foreach (CodeEntity se in SourceCodeLines)
            {
                se.Sources = this;
            }
            PseudoMacroTableSingletone.Clear();
            MacroParametersParser = new PositionMacroParametersParser(this);
        }

        public Processor(List<CodeEntity> strs)
        {
            //парсим строки в объектное представление
            SourceCodeLines = strs;
            //назначаем родителя для исходных строк
            foreach (CodeEntity se in SourceCodeLines)
            {
                se.Sources = this;
            }
            MacroParametersParser = new PositionMacroParametersParser(this);
        }

        public void MacroSubstitution(CodeEntity se, Macro te)
        {
            List<CodeEntity> localMbMacroCall = new List<CodeEntity>();
            foreach (CodeEntity mc in PseudoMacroCalls.ToArray())
            {
                if (mc.Operation == _currentMacroName)
                {
                    Macro currentTe = MacrosStorage.SearchInTMO(_currentMacroName);
                    currentTe.PreviousMacros = te;

                    CheckSourceEntity.CheckMacroSubstitution(mc, currentTe);
                    CheckBody.CheckMacroRun(mc, te, currentTe);

                    // Обработаем параметры макроса
                    var processedMacroBody = ProcessMacroParams(currentTe, mc.Operands);

                    var calledProcessor = currentTe.CallMacro(processedMacroBody);
                    //localMbMacroCall.AddRange(calledProcessor.PseudoMacroCalls);

                    // результат макроподстановки
                    List<CodeEntity> macroSubs = new List<CodeEntity>();
                    foreach (CodeEntity str in calledProcessor.AssemblerCode)
                    {
                        CodeEntity macroSubsEntity = Helpers.Print(str);
                        macroSubs.Add(macroSubsEntity);
                        if (!Helpers.IsAssemblerDirective(macroSubsEntity.Operation) && !Helpers.IsKeyWord(macroSubsEntity.Operation))
                        {
                            int n = 0;
                            List<CodeEntity> list = PseudoMacroCalls.FindAll(x => x.Operation == macroSubsEntity.Operation);
                            if (list.Count != 0)
                                n = list.Max(x => x.CallNumber);
                            PseudoMacroCalls.Add(macroSubsEntity);
                            PseudoMacroTableSingletone.AddSourceEntity(se);
                            macroSubsEntity.IsRemove = true;
                               if (list.Count > 0)
                            {
                                macroSubsEntity.CallNumber = n + 1;
                            }
                        }
                    }
                    // Заменяем в результате макровызов на результат макроподстановки
                    for (int i = 0; i < AssemblerCode.Count; i++)
                    {
                        if (AssemblerCode[i].SourceString == mc.SourceString && AssemblerCode[i].IsRemove == true && mc.CallNumber == AssemblerCode[i].CallNumber)
                        {
                            AssemblerCode.Remove(AssemblerCode[i]);
                            AssemblerCode.InsertRange(i, macroSubs);
                            i += macroSubs.Count - 1;
                        }
                    }
                }
            }
            

            foreach (CodeEntity sourceEntity in PseudoMacroCalls)
            {
                Macro currentTe = MacrosStorage.SearchInTMO(sourceEntity.Operation);
                if (MacrosStorage.IsInTMO(sourceEntity.Operation))
                {
                    CheckSourceEntity.CheckMacroSubstitution(sourceEntity, currentTe);
                    CheckBody.CheckMacroRun(sourceEntity, te, currentTe);
                }
            }
        }
        public bool CheckPseudoMacro()
        {

            bool flag = false;
            int index = 0;
            List<CodeEntity> tempAssemblerCode = new List<CodeEntity>(AssemblerCode);
            foreach (CodeEntity se in tempAssemblerCode)
            {
                Macro tempMacro = MacrosStorage.SearchInTMO(se.Operation);
                if (MacrosStorage.IsInTMO(se.Operation))
                {
                    int temp = 0;
                    AssemblerCode.RemoveAt(index);
                    CheckSourceEntity.CheckMacroSubstitution(se, tempMacro);
                    CheckBody.CheckMacroRun(se, MacrosStorage.Root, tempMacro);

                    var processedMacroBody = ProcessMacroParams(tempMacro, se.Operands);

                    var calledProcessor = tempMacro.CallMacro(processedMacroBody);
                    foreach (CodeEntity entity2 in calledProcessor.AssemblerCode)
                    {
                        if (entity2.Label != null && entity2.Label.Contains('.'))
                            entity2.Label = "";
                        this.AssemblerCode.Insert(index, Helpers.Print(entity2));
                        temp++;
                    }
                    flag = true;
                    index += temp - 1;
                }
                index++;
            }
            return flag;
        }
        /// <summary>
        /// Шаг первого прохода
        /// </summary>
        public void FirstRunStep(CodeEntity se, Macro te)
        {
            string operation = se.Operation;
            string label = se.Label;
            List<string> operands = se.Operands;

            CheckSourceEntity.CheckLabel(se);
            CheckSourceEntity.CheckForbiddenConditionDirective(se);
            if (label != null && operation == null)
                throw new CustomException("Метка не может быть описана без директивы ассемблера");

            if (label != null && _macroCount != 0 && !(label.IndexOf('%') == 0) && operation.ToUpper() != "MACRO")
            {
                throw new CustomException($"Использование метки в макросе запрещено");
            }

            if (operation == "END")
            {
                if (_macroCount != 0)
                    throw new CustomException("Неверное кол-во директив MACRO/MEND");
                for (int i = 0; i < 10; i++)
                    CheckPseudoMacro();
                CheckSourceEntity.CheckEnd(se, _macroCount);
                PseudoMacroTableSingletone.CheckPseudoMacro();
                AssemblerCode.Add(Helpers.Print(se));
            }
            else if (operation == "START")
            {
                if (se.Operands.Count() == 1)
                {
                    if (int.TryParse(se.Operands[0], out int res6))
                    {
                        if (int.Parse(se.Operands[0]) >= 0)
                        {
                            AssemblerCode.Add(se);
                        }
                        else
                            throw new CustomException("Неверный операнд при START");

                    }
                    else
                        throw new CustomException("Неверный операнд при START");
                }
                else if (se.Operands.Count() == 0)
                    AssemblerCode.Add(se);
            }
            else if (se.Operands.Count() == 2 && se.Operands[0] == "START")
            {
                    if (int.TryParse(se.Operands[1], out int res6))
                    {
                        if (int.Parse(se.Operands[1]) >= 0)
                        {
                            AssemblerCode.Add(se);
                        }
                        else
                            throw new CustomException("Неверный операнд при START");
                    }
                    else
                        throw new CustomException("Неверный операнд при START");
            }
            else if (operation == Directives.Variable && _macroCount == 0)
            {
                CheckSourceEntity.CheckVariable(se);
                if (operands.Count == 1)
                    VariablesStorage.Entities.Add(new Variable(operands[0], null));
                else
                {
                    if (VariablesStorage.IsInVariablesStorage(se.Operands[1].Trim('$')) && se.Operands[1].StartsWith("$"))
                    {
                        se.Operands[1] = Convert.ToString(VariablesStorage.Find(se.Operands[1].Trim('$')).Value);
                    }
                    VariablesStorage.Entities.Add(new Variable(operands[0], operands[1]));
                }
                    
            }
            else if (operation == "SET" && _macroCount == 0)
            {
                CheckSourceEntity.CheckSet(se, te);
                if (VariablesStorage.IsInVariablesStorage(se.Operands[0]))
                {
                    if (VariablesStorage.IsInVariablesStorage(se.Operands[1].Trim('$')) && se.Operands[1].StartsWith("$"))
                    {
                        se.Operands[1] = Convert.ToString(VariablesStorage.Find(se.Operands[1].Trim('$')).Value);
                    }
                    VariablesStorage.Find(se.Operands[0]).Value = se.Operands[1];
                }
            }
            else if (operation == "INC" && _macroCount == 0)
            {
                CheckSourceEntity.CheckInc(se, te);
                if (VariablesStorage.IsInVariablesStorage(operands[0]))
                {
                    int t = Int32.Parse(VariablesStorage.Find(operands[0]).Value);
                    VariablesStorage.Find(operands[0]).Value = t.ToString();
                }
                //if (te.Parameters != null && te.Parameters.Any(e => e.Name == operands[0] + "_" + te.Name))
                //{
                //    int value1 = int.Parse(te.Dict[operands[0] + "_" + te.Name]);
                //    value1++;
                //    te.Dict[operands[0] + "_" + te.Name] = value1.ToString();
                //}
            }
            else if (operation == "MACRO")
            {
                if (_macroCount == 0)
                {
                    CheckSourceEntity.CheckMacro(se, _macroCount);
                    Macro currentTe = new Macro()
                    {
                        Name = label,
                        Parameters = MacroParametersParser.Parse(operands, label)
                    };

                    currentTe.ParentMacros = te;
                    te.ChildrenMacros.Add(currentTe);

                    MacrosStorage.Entities.Add(currentTe);
                    CheckMacros.CheckLocalTmo();
                    _currentMacroName = label;

                }
                else if (_macroCount > 0)
                {
                    MacrosStorage.SearchInTMO(_currentMacroName).Body.Add(se);
                }
                else
                {
                    throw new CustomException(ProcessorErrorMessages.IncorrectMacroMendCount);
                }
                _macroCount++;

            }
            else if (operation == "MEND")
            {
                if (_macroCount > 1)
                {
                    MacrosStorage.SearchInTMO(_currentMacroName).Body.Add(se);
                }
                CheckSourceEntity.CheckMend(se, _macroCount);
                _macroCount--;

                if (_macroCount == 0)
                {
                    MacroSubstitution(se, te);
                }
            }
            else
            {
                
                if (_macroCount > 0)
                {
                    MacrosStorage.SearchInTMO(this._currentMacroName).Body.Add(se);
                }
                else
                {
                    if (te == MacrosStorage.Root && operation.In("IF", "ELSE", "ENDIF", "WHILE", "ENDW"))
                    {
                        throw new CustomException($"{ProcessorErrorMessages.UseOnlyInsideMacro_1} {operation} {ProcessorErrorMessages.UseOnlyInsideMacro_2} ({se.SourceString})");
                    }
                    
                    // макровызов
                    if (MacrosStorage.IsInTMO(operation))
                    {
                        
                        Macro currentTe = MacrosStorage.SearchInTMO(operation);
                        currentTe.PreviousMacros = te;

                        CheckSourceEntity.CheckMacroSubstitution(se, currentTe);
                        CheckBody.CheckMacroRun(se, te, currentTe);

                        // Обработаем параметры макроса
                        var processedMacroBody = ProcessMacroParams(currentTe, operands);

                        var calledProcessor = currentTe.CallMacro(processedMacroBody);

                        // Если после макровызова есть описанный, но не вызванный макрос - ошибка
                        foreach (CodeEntity sourceEntity in PseudoMacroCalls)
                        {
                            Macro teCur = MacrosStorage.SearchInTMO(sourceEntity.Operation);
                            if (MacrosStorage.IsInTMO(sourceEntity.Operation))
                            {
                                CheckBody.CheckMacroRun(sourceEntity, te, teCur);
                            }
                        }
                        

                        PseudoMacroCalls.AddRange(calledProcessor.PseudoMacroCalls);
                        foreach (CodeEntity str in calledProcessor.AssemblerCode)
                        {
                            AssemblerCode.Add(Helpers.Print(str));
                        }
                    }
                    else
                    {
                        // Добавляем строку в список подозрительных на макровызов и в результат
                        se = Helpers.Print(se);
                        if (_macroCount == 0 && !Helpers.IsAssemblerDirective(se.Operation) && !Helpers.IsKeyWord(se.Operation))
                        {
                            se.IsRemove = true;
                            List<CodeEntity> list = PseudoMacroCalls.FindAll(x => x.Operation == se.Operation);
                            if (list.Count > 0)
                            {
                                int n = list.Max(x => x.CallNumber);
                                se.CallNumber = n + 1;
                            }
                            PseudoMacroCalls.Add(se);
                            PseudoMacroTableSingletone.AddSourceEntity(se);
                        }
                        if (se.Label != null && se.Label.Contains('%'))
                            se.Label = "";
                        AssemblerCode.Add(se);
                    }
                }
            }
        }

        /// <summary>
        /// Парсит массив строк в масссив SourceEntity, но только до появления первого END в качестве операции
        /// </summary>
        public static List<CodeEntity> ParseSourceCode(IEnumerable<string> strs)
        {
            List<CodeEntity> result = new List<CodeEntity>();
            foreach (string s in strs)
            {
                // пропускаем пустую строку
                if (String.IsNullOrEmpty(s.Trim()))
                    continue;
                string currentString = s.ToUpper().Trim();
                CodeEntity se = new CodeEntity() { SourceString = currentString };

                //разборка метки
                string firstToken = currentString.Split(' ')[0].Trim();
                int labelSeparatorIndex = firstToken.IndexOf(":");
                if (labelSeparatorIndex > 0 && (!currentString.Contains("BYTE") || currentString.IndexOf(':') < currentString.IndexOf("C'")) && !firstToken.Contains('%'))
                {
                    se.Label = currentString.Split(':')[0].Trim();

                    currentString = currentString.Remove(0, currentString.Split(':')[0].Length + 1).Trim();
                }
                else
                {
                    if (currentString.IndexOf("%") == 0)
                    {
                        se.Label = currentString.Split(' ')[0].Trim();
                        currentString = currentString.Remove(0, currentString.Split(' ')[0].Length).Trim();
                    }
                }

                if (currentString.Split(null as char[], StringSplitOptions.RemoveEmptyEntries).Length > 0)
                {
                    se.Operation = currentString.Split(null as char[], StringSplitOptions.RemoveEmptyEntries)[0].Trim();
                    currentString = currentString.Remove(0, currentString.Split(null as char[], StringSplitOptions.RemoveEmptyEntries)[0].Length).Trim();
                }

                if (se.Operation == "BYTE")
                {
                    se.Operands.Add(currentString.Trim());
                }
                else
                {
                    for (int i = 0; i < currentString.Split(null as char[], StringSplitOptions.RemoveEmptyEntries).Length; i++)
                    {
                        se.Operands.Add(currentString.Split(null as char[], StringSplitOptions.RemoveEmptyEntries)[i].Trim());
                    }
                }

                //название проги или макроса - в поле метки
                if (se.Operands.Count > 0 && se.Operands[0] == "MACRO")
                {
                    se.Label = se.Operation;
                    se.Operation = se.Operands[0];

                    cm = se.Label;

                    for (int i = 1; i < se.Operands.Count; i++)
                    {
                        se.Operands[i - 1] = se.Operands[i];
                    }
                    se.Operands.RemoveAt(se.Operands.Count - 1);
                }
                result.Add(se);

                //Читаем только до энда
                if (se.Operation == "END")
                {
                    return result;
                }
            }

            return result;
        }

        /// <summary>
        /// Произвести подстановку параметров при макровызове.
        /// </summary>
        /// <param name="macro">Макрос.</param>
        /// <param name="passedParams">Переданные параметры.</param>
        /// <returns>Результат подстановки параметров - измененное тело макроса.</returns>
        private List<CodeEntity> ProcessMacroParams(Macro macro, IEnumerable<string> passedParams)
        {
            // First key param index in the params list
            int firstKeyParamIndex = -1;

            var first = passedParams.FirstOrDefault(x => x.Contains("="));
            if (first != null)
            {
                firstKeyParamIndex = Array.IndexOf(passedParams.ToArray(), first);
                if (passedParams.Any(x => !x.Contains("=") && Array.IndexOf(passedParams.ToArray(), x) > firstKeyParamIndex))
                {
                    throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroCallParameters, macro.Name));
                }
            }
            if (firstKeyParamIndex != macro.FirstKeyParameterIdx)
            {
                throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroCallParameters, macro.Name));
            }

            // формируем локальную область видимости (параметры в виде key-value)
            macro.Dict = new Dictionary<string, string>();

            // Delegate to process positioned params
            Action ParsePositionedParams = delegate ()
            {
                // If there is no key params, get all params as positioned
                int localFirstParamIndex = firstKeyParamIndex >= 0 ? firstKeyParamIndex : passedParams.Count();
                for (int i = 0; i < localFirstParamIndex; i++)
                {
                    string currentParam = passedParams.ToArray()[i];
                    var variable = currentParam.StartsWith("$") ? VariablesStorage.Entities.FirstOrDefault(e => e.Name.EqualsIgnoreCase(currentParam.Trim('$'))) : null;
                    if (variable == null && Helpers.AllKeywords.Contains(currentParam))
                    {
                        throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroParameterValue, currentParam));
                    }
                    if (variable != null && variable.Value == null)
                    {
                        throw new CustomException(string.Format(ProcessorErrorMessages.MacroParameterIsEmptyVariable, currentParam));
                    }

                    string curerntParamValue = variable?.Value.ToString() ?? currentParam;
                    try
                    {
                        macro.Dict.Add(macro.Parameters[i].Name, curerntParamValue);
                        if (macro.TypeDict.ContainsKey(macro.Parameters[i].Name))
                        {
                            macro.TypeDict.Remove(macro.Parameters[i].Name);
                        }
                        macro.TypeDict.Add(macro.Parameters[i].Name, "undef");
                    }
                    catch (Exception)
                    {
                        throw new CustomException(string.Format(ProcessorErrorMessages.MacroParameterIsEmptyVariable, currentParam));
                    }
                }
            };

            // Delegate to process key params
            Action ParseKeyParams = delegate ()
            {
                // If there is no key params - exit
                if (firstKeyParamIndex >= 0)
                {
                    for (int i = firstKeyParamIndex; i < passedParams.Count(); i++)
                    {
                        string currentParameter = passedParams.ToArray()[i];
                        string[] vals = currentParameter.Split('=');
                        if (vals.Length != 2)
                        {
                            throw new CustomException(string.Format(ProcessorErrorMessages.IcorrectMacroCallKeyParameter, macro.Name, currentParameter));
                        }

                        var macroParameter = vals[0].Contains("_") ? macro.Parameters.FirstOrDefault(e => e.Name == vals[0]) : macro.Parameters.FirstOrDefault(e => e.Name == vals[0] + "_" + macro.Name);
                        if (macroParameter == null)
                        {
                            throw new CustomException(string.Format(ProcessorErrorMessages.ParameterDoesNotExists, vals[0]));
                        }
                        if (macroParameter.Type != MacroParameterTypes.Key)
                        {
                            throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroParameterType, vals[0]));
                        }

                        var passedValue = vals[1];
                        string value = "";
                        if (string.IsNullOrEmpty(passedValue))
                        {
                            throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroParameterValue, currentParameter));
                        }
                        else
                        {
                            var variable = vals[1].StartsWith("$") ? VariablesStorage.Entities.FirstOrDefault(e => e.Name.EqualsIgnoreCase(vals[1].Trim('$'))) : null;
                            if (variable == null && Helpers.AllKeywords.Contains(vals[1]))
                            {
                                throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroParameterValue, currentParameter));
                            }
                            if (variable != null && variable.Value == null)
                            {
                                throw new CustomException(string.Format(ProcessorErrorMessages.MacroParameterIsEmptyVariable, currentParameter));
                            }
                            value = variable?.Value.ToString() ?? vals[1];
                        }

                        if (macro.Dict.Keys.Contains(vals[0]))
                        {
                            throw new CustomException(string.Format(ProcessorErrorMessages.DublicateMacroCallParameter, vals[0]));
                        }
                        if (vals[0].Contains("_"))
                        {
                            macro.Dict.Add(vals[0], value);
                            if (macro.TypeDict.ContainsKey(vals[0]))
                            {
                                macro.TypeDict.Remove(vals[0]);
                            }
                            macro.TypeDict.Add(vals[0], "undef");
                        }
                        else
                        {
                            if (macro.TypeDict.ContainsKey(vals[0] + "_" + macro.Name))
                            {
                                macro.TypeDict.Remove(vals[0] + "_" + macro.Name);
                            }
                            macro.Dict.Add(vals[0] + "_" + macro.Name, value);
                            macro.TypeDict.Add(vals[0] + "_" + macro.Name, "undef");
                        }
                    }
                }
                for (int i = 0; i < macro.Parameters.Count(); i++)
                {

                    if (macro.Parameters[i].Type == MacroParameterTypes.Key)
                    {
                        if (macro.ParentMacros != null)
                        {
                            int temp;
                            string defVal = macro.Parameters[i].DefaultValue;
                            if (int.TryParse(macro.Dict[macro.Parameters[i].Name], out temp) == false && macro.ParentMacros.Dict.Keys.Contains(defVal.Trim('$') + "_" + macro.ParentMacros.Name) && defVal.StartsWith("$"))
                            {
                                defVal = macro.ParentMacros.Dict[defVal.Trim('$') + "_" + macro.ParentMacros.Name];
                                macro.Dict.Remove(macro.Parameters[i].Name);
                                macro.Dict.Add(macro.Parameters[i].Name, defVal);
                            }
                        }
                    }
                }
            };

            ParsePositionedParams();
            ParseKeyParams();

            var processedBody = macro.Body.Select(e => (CodeEntity)e.Clone()).ToList();

            // замена параметров в макросе на числа
            var macroCount = 0;
            foreach (var sourceLine in processedBody)
            {
                if (sourceLine.Operation == "MACRO") macroCount++;
                if (sourceLine.Operation == "MEND") macroCount--;
                if (macroCount != 0) continue;

                if (sourceLine.Operation.EqualsIgnoreCase("WHILE"))
                {
                    if (sourceLine.Operands.Count > 0)
                    {
                        foreach (var sign in Helpers.ComparisonSigns)
                        {
                            var t = sourceLine.Operands[0].Split(new string[] { sign }, StringSplitOptions.None);
                            if (t.Length == 2)
                            {
                                if (macro.Parameters.Any(e => e.Name == t[0].Trim() + "_" + macro.Name))
                                {
                                    //t[0] = macro.Dict[t[0].Trim()].ToString();
                                }
                                if (macro.Parameters.Any(e => e.Name == t[1].Trim() + "_" + macro.Name))
                                {
                                    //t[1] = macro.Dict[t[1].Trim()].ToString();
                                }
                                sourceLine.Operands[0] = t[0] + sign + t[1];
                                break;
                            }
                        }
                    }
                    else
                    {
                        throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectDirectiveUsage, sourceLine.Operation));
                    }
                }
                else if (sourceLine.Operation.In("SET", "INC", "ADD", "JMP"))
                {
                    //if (sourceLine.Operation == "INC")
                    //{
                    //    KeyValuePair<string, int> fnd = new KeyValuePair<string, int>();
                    //    foreach (var x in macro.Dict)
                    //    {
                    //        if (x.Key == sourceLine.Operands[0])
                    //        {
                    //            fnd = x;
                    //        }
                    //    }
                    //    if (macro.Parameters.Any(e => e.Name == sourceLine.Operands[0].Trim()))
                    //    {
                    //        int tmp = fnd.Value + 1;
                    //        //MessageBox.Show(tmp.ToString());
                    //        macro.Dict.Remove(sourceLine.Operands[0]);
                    //        macro.Dict.Add(sourceLine.Operands[0], tmp);
                    //    }
                    //}
                    continue;
                }
                //else if (!Helpers.IsMacroName(sourceLine.Operation)) 
                //{
                //    for (int i = 0; i < sourceLine.Operands.Count; i++)
                //    {
                //        var currentOperand = sourceLine.Operands[i];
                //        if (macro.Dict.Keys.Contains(currentOperand + "_" + macro.Name))
                //        {
                //            sourceLine.Operands[i] = macro.Dict[currentOperand + "_" + macro.Name].ToString();
                //        }

                //        if (currentOperand.Contains("="))
                //        {
                //            string[] t = currentOperand.Split(new string[] { "=" }, StringSplitOptions.None);
                //            if (t.Length == 2)
                //            {
                //                if (macro.Parameters.Any(e => e.Name == t[1].Trim() + "_" + macro.Name))
                //                {
                //                    t[1] = macro.Dict[t[1].Trim() + "_" + macro.Name].ToString();
                //                }
                //                sourceLine.Operands[i] = t[0] + "=" + t[1];
                //            }
                //        }
                //    }
                //}
            }

            //foreach (var se in processedBody)
            //{
            //    if (se.Operation != "IF" && se.Operation != "WHILE" && se.Operation != "INC" && se.Operation != "SET" && se.Operation != "ADD" && se.Operation != "JMP")
            //    {
            //        for (int i = 0; i < se.Operands.Count; i++)
            //        {
            //            if (macro.Dict.Keys.Contains(se.Operands[i].Trim('$') + "_" + macro.Name) && se.Operands[i].StartsWith("$"))
            //            {
            //                se.Operands[i] = macro.Dict[se.Operands[i].Trim('$') + "_" + macro.Name].ToString();
            //            }
            //        }
            //    }
            //}

            return processedBody;
        }
    }


    public static class CheckSourceEntity
    {
        /// <summary>
        /// Проверка на метку (может быть пустая или много двоеточий)
        /// </summary>
        /// <param name="se">строка с операцией меткой</param>
        public static void CheckLabel(CodeEntity se)
        {
            if (se.SourceString.Split(':').Length > 2 && se.Operation != "BYTE")
            {
                throw new CustomException($"{ProcessorErrorMessages.ExtraColonInLine} ({se.SourceString})");
            }
            if (se.SourceString.Split(':').Length > 1 && string.IsNullOrEmpty(se.SourceString.Split(':')[0]))
            {
                throw new CustomException($"{ProcessorErrorMessages.ExtraColonInLine} ({se.SourceString})");
            }
        }

        /// <summary>
        /// Проверка строки с операцией MACRO
        /// </summary>
        /// <param name="se">строка с операцией MACRO</param>
        public static void CheckMacro(CodeEntity se, int macroCount)
        {
            if (se.SourceString.Contains(":"))
            {
                throw new CustomException($"{ProcessorErrorMessages.LabesInMacroDefinition} ({se.SourceString})");
            }
            if (string.IsNullOrEmpty(se.Label) || !Helpers.IsLabel(se.Label))
            {
                throw new CustomException($"{ProcessorErrorMessages.IncorrectMacroName} ({se.SourceString})");
            }
            if (MacrosStorage.IsInTMO(se.Label))
            {
                throw new CustomException($"{ProcessorErrorMessages.MacrosAleradyExists} ({se.Label}): {se.SourceString}");
            }
            Helpers.CheckNames(se.Label);
        }

        /// <summary>
        /// Проверка строки с операцией MEND
        /// </summary>
        /// <param name="se">строка с операцией MEND</param>
        public static void CheckMend(CodeEntity se, int macroCount)
        {
            if (se.Operands.Count != 0)
            {
                throw new CustomException($"{ProcessorErrorMessages.MendWithParameters} ({se.SourceString})");
            }
            if (!string.IsNullOrEmpty(se.Label))
            {
                throw new CustomException($"{ProcessorErrorMessages.MendWithLabel} ({se.SourceString})");
            }
            if (macroCount == 0)
            {
                throw new CustomException($"{ProcessorErrorMessages.IncorrectMacroMendCount} ({se.SourceString})");
            }
        }

        /// <summary>
        /// Проверка строки с операцией END
        /// </summary>
        /// <param name="se">строка с операцией END</param>
        public static void CheckEnd(CodeEntity se, int macroCount)
        {
            if (macroCount != 0)
            {
                throw new CustomException($"{ProcessorErrorMessages.IncorrectMacroMendCount} ({se.SourceString})");
            }
        }

        /// <summary>
        /// Проверка макроподстановки
        /// </summary>
        public static void CheckMacroSubstitution(CodeEntity se, Macro macro)
        {
            if (se.Operands.Count != macro.Parameters.Count)
            {
                // Вставка параметров с дефолтным значением
                macro.Parameters
                  .Where(x => x.DefaultValue != "" && x.Type == MacroParameterTypes.Key && se.Operands.All(y => !y.Split('=')[0].Equals(x.Name.ToUpper().Split('_')[0])))
                  .ToList()
                  .ForEach(x => se.Operands.Add(x.Name.ToUpper() + "=" + x.DefaultValue));

                if (se.Operands.Count != macro.Parameters.Count)
                {
                    throw new CustomException("Некорректное количество параметров. Введено: " + se.Operands.Count + ". Ожидается: " + macro.Parameters.Count);
                }
            }
            if (!string.IsNullOrEmpty(se.Label))
            {
                throw new CustomException("При макровызове макроса не должно быть меток: " + se.SourceString);
            }
        }

        /// <summary>
        /// Проверка на запрещенные условные директивы.
        /// </summary>
        public static void CheckForbiddenConditionDirective(CodeEntity se)
        {
            if (Helpers.IsForbiddenConditionDirective(se.Operation))
            {
                throw new CustomException($"Директива {se.Operation} запрещена ({se.SourceString})");
            }
        }

        /// <summary>
        /// Проверка строки с операцией Directives.Variable
        /// </summary>
        /// <param name="se">строка с операцией Directives.Variable</param>
        public static void CheckVariable(CodeEntity se)
        {
            if (se.Operands.Count > 0 && VariablesStorage.IsInVariablesStorage(se.Operands[0]))
            {
                throw new CustomException($"{ProcessorErrorMessages.VariableAleradyExists} ({se.SourceString})");
            }
            if (!String.IsNullOrEmpty(se.Label))
            {
                throw new CustomException($"{ProcessorErrorMessages.VariableDefinitionWithLabel} ({se.SourceString})");
            }
            if (se.Operands.Count == 2)
            {
                if (!Helpers.IsLabel(se.Operands[0]))
                {
                    throw new CustomException($"{ProcessorErrorMessages.IncorrectVariableName} ({se.SourceString})");
                }
            }
            else if (se.Operands.Count == 1)
            {
                if (!Helpers.IsLabel(se.Operands[0]))
                {
                    throw new CustomException($"{ProcessorErrorMessages.IncorrectVariableName} ({se.SourceString})");
                }
            }
            else
            {
                throw new CustomException($"{ProcessorErrorMessages.VariableIncorrectOperandsCount} ({se.SourceString})");
            }
            Helpers.CheckNames(se.Operands[0]);
        }

        /// <summary>
        /// Проверка строки с операцией SET
        /// </summary>
        /// <param name="se">строка с операцией SET</param>
        public static void CheckSet(CodeEntity se, Macro te)
        {
            if (!string.IsNullOrEmpty(se.Label))
            {
                throw new CustomException($"{ProcessorErrorMessages.SetWithLabel} ({se.SourceString})");
            }
            if (se.Operands.Count == 2)
            {
                List<string> prms = new List<string>();
                foreach (Macro mc in MacrosStorage.Entities)
                {
                    foreach (MacroParameter mp in mc.Parameters)
                    {
                        prms.Add(mp.Name);
                    }
                }
                if (!VariablesStorage.IsInVariablesStorage(se.Operands[0]) && !prms.Contains(se.Operands[0] + "_" + te.Name))
                {
                    throw new CustomException($"{ProcessorErrorMessages.IncorrectVariableName} ({se.SourceString})");
                }
                foreach (Dictionary<List<string>, Macro> dict in VariablesStorage.WhileVar)
                {
                    if (dict.Keys.First().Contains(se.Operands[0]) && dict.Values.First() != te)
                    {
                        throw new CustomException($"{ProcessorErrorMessages.VariableIsLoopCounter} (Переменная: {se.Operands[0]}): {se.SourceString}");
                    }
                }
            }
            else
            {
                throw new CustomException($"{ProcessorErrorMessages.SetIncorrectOperands} ({se.SourceString})");
            }
        }

        /// <summary>
        /// Проверка строки с операцией INC
        /// </summary>
        /// <param name="se">строка с операцией INC</param>
        public static void CheckInc(CodeEntity se, Macro te)
        {
            List<string> prms = new List<string>();
            foreach (Macro mc in MacrosStorage.Entities)
            {
                foreach (MacroParameter mp in mc.Parameters)
                {
                    prms.Add(mp.Name);
                }
            }
            if (!string.IsNullOrEmpty(se.Label))
            {
                throw new CustomException($"{ProcessorErrorMessages.IncWithLabel} ({se.SourceString})");
            }
            if (se.Operands.Count != 1)
            {
                throw new CustomException($"{ProcessorErrorMessages.IncIncorrectOperandsCount} ({se.SourceString})");
            }
            if (!VariablesStorage.IsInVariablesStorage(se.Operands[0]) && !prms.Contains(se.Operands[0] + "_" + te.Name))
            {
                throw new CustomException($"{ProcessorErrorMessages.IncorrectVariableName} ({se.SourceString})");
            }
            //if (VariablesStorage.Find(se.Operands[0]).Value == null)
            //{
            //    throw new CustomException($"{ProcessorErrorMessages.NullVariable} ({se.Operands[0]})");
            //}
            foreach (Dictionary<List<string>, Macro> dict in VariablesStorage.WhileVar)
            {
                if (dict.Keys.First().Contains(se.Operands[0]) && dict.Values.First() != te)
                {
                    throw new CustomException($"{ProcessorErrorMessages.VariableIsLoopCounter} (Переменная: {se.Operands[0]}) {se.SourceString}");
                }
            }
        }

    }

    public static class CheckBody
    {
        /// <summary>
        /// Проверка макроподстановки
        /// </summary>
        public static void CheckMacroRun(CodeEntity se, Macro parent, Macro child)
        {
            Macro current = parent;
            List<Macro> list = new List<Macro>();
            while (current.PreviousMacros != null)
            {
                if (list.Contains(current))
                {
                    throw new CustomException(ProcessorErrorMessages.Recursion);
                }
                list.Add(current);
                current = current.PreviousMacros;
            }
            if (MacrosStorage.IsInTMO(child.Name) && parent.Name == child.Name)
            {
                throw new CustomException($"{ProcessorErrorMessages.SelfMacroCall} (Макрос: {child.Name})");
            }
        }
    }
}
