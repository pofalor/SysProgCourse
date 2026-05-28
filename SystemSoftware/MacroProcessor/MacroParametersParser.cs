
using System;
using System.Collections.Generic;
using System.Linq;
using SystemSoftware.Common;
using SystemSoftware.Resources;

namespace SystemSoftware.MacroProcessor
{
	/// <summary>
	/// Утилита для парсинга параметров из строки.
	/// </summary>
	public abstract class MacroParametersParser
	{
		protected readonly Processor Processor;

		public MacroParametersParser(Processor processor)
		{
			Processor = processor;
		}

		/// <summary>
		/// Распарсить строку в параметры.
		/// </summary>
		/// <param name="operands">Операнды.</param>
		/// <returns>Список параметров.</returns>
		public abstract List<MacroParameter> Parse(List<string> operands, string macroName);

		protected static bool HasOperands(List<string> operands)
		{
			return operands?.Any() ?? false;
		}

		protected static string BuildParameterName(string parameterName, string macroName)
		{
			return parameterName + "_" + macroName;
		}

		protected static void EnsureUniqueParameter(List<MacroParameter> parameters, string parameterName, string macroName, string sourceOperand)
		{
			if (parameters.Any(e => e.Name == BuildParameterName(parameterName, macroName)))
			{
				throw new CustomException(string.Format(ProcessorErrorMessages.MacroParameterDublicate, sourceOperand));
			}
		}

		protected static void EnsureValidPositionParameter(string parameterName, string sourceOperand)
		{
			if (!Helpers.IsLabel(parameterName))
			{
				throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroParameterName, sourceOperand));
			}
		}

		protected static KeyValuePair<string, string> ParseKeyParameter(string operand)
		{
			var vals = operand.Split('=');
			if (vals.Length != 2)
			{
				throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroDefinitionParameter, operand));
			}

			return new KeyValuePair<string, string>(vals[0], vals[1]);
		}

		protected static void EnsureValidKeyParameter(string parameterName, string defaultValue, string sourceOperand)
		{
			if (!Helpers.IsLabel(parameterName))
			{
				throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroDefinitionParameter, sourceOperand));
			}

			if (!string.IsNullOrEmpty(defaultValue) && Helpers.AllKeywords.Contains(defaultValue))
			{
				throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroDefinitionParameterDefault, sourceOperand));
			}
		}

		protected static MacroParameter CreatePositionParameter(string parameterName, string macroName)
		{
			return new MacroParameter(BuildParameterName(parameterName, macroName), MacroParameterTypes.Position);
		}

		protected static MacroParameter CreateKeyParameter(string parameterName, string macroName, string defaultValue)
		{
			return new MacroParameter(BuildParameterName(parameterName, macroName), MacroParameterTypes.Key, defaultValue);
		}
	}

	/// <summary>
	/// Утилита для парсинга позиционных параметров.
	/// </summary>
	public class PositionMacroParametersParser : MacroParametersParser
	{
		public PositionMacroParametersParser(Processor processor)
			: base(processor)
		{

		}

		/// <summary>
		/// Распарсить строку в параметры.
		/// </summary>
		/// <param name="operands">Операнды.</param>
		/// <returns>Список параметров.</returns>
		public override List<MacroParameter> Parse(List<string> operands, string macroName)
		{
			if (!HasOperands(operands))
			{
				return new List<MacroParameter>();
			}

			var parameters = new List<MacroParameter>();
			foreach (string currentOperand in operands)
			{
				EnsureUniqueParameter(parameters, currentOperand, macroName, currentOperand);
				EnsureValidPositionParameter(currentOperand, currentOperand);
				parameters.Add(CreatePositionParameter(currentOperand, macroName));
			}

			return parameters;
		}
	}

	/// <summary>
	/// Утилита для парсинга ключевых параметров.
	/// </summary>
	public class KeyMacroParametersParser : MacroParametersParser
	{
		public KeyMacroParametersParser(Processor processor)
			: base(processor)
		{

		}

		/// <summary>
		/// Распарсить строку в параметры.
		/// </summary>
		/// <param name="operands">Операнды.</param>
		/// <returns>Список параметров.</returns>
		public override List<MacroParameter> Parse(List<string> operands, string macroName)
		{
			if (!HasOperands(operands))
			{
				return new List<MacroParameter>();
			}

			var parameters = new List<MacroParameter>();

			// Проверить корректность имени
			foreach (string currentOperand in operands)
			{
				var parameterParts = ParseKeyParameter(currentOperand);
				var parameterName = parameterParts.Key;
				var defaultValue = parameterParts.Value;

				EnsureUniqueParameter(parameters, parameterName, macroName, currentOperand);
				EnsureValidKeyParameter(parameterName, defaultValue, currentOperand);
				parameters.Add(CreateKeyParameter(parameterName, macroName, defaultValue));
			}

			return parameters;
		}
	}

	/// <summary>
	/// Утилита для парсинга смешанных параметров.
	/// </summary>
	public class MixedMacroParametersParser : MacroParametersParser
	{
		public MixedMacroParametersParser(Processor processor)
			: base(processor)
		{

		}

		/// <summary>
		/// Распарсить строку в параметры.
		/// </summary>
		/// <param name="operands">Операнды.</param>
		/// <returns>Список параметров.</returns>
		public override List<MacroParameter> Parse(List<string> operands, string macroName)
		{
            if (!HasOperands(operands))
			{
				return new List<MacroParameter>();
			}

			var parameters = new List<MacroParameter>();
			var operandsArray = operands.ToArray();

			var firstKeyParameterIdx = Array.IndexOf(operandsArray, operands.FirstOrDefault(x => x.Contains("=")));
			if (firstKeyParameterIdx != -1)
			{
                if (operands.Any(x => !x.Contains("=") && Array.IndexOf(operandsArray, x) > firstKeyParameterIdx))
				{
					throw new CustomException(string.Format(ProcessorErrorMessages.IncorrectMacroDefinitionParameters, macroName));
				}
			}

            // Проверить корректность позиционных параметров
			var lastPositionParameterIdx = firstKeyParameterIdx >= 0 ? firstKeyParameterIdx : operands.Count();
			for (int i = 0; i < lastPositionParameterIdx; i++)
			{
				var currentOperand = operandsArray[i];

				EnsureUniqueParameter(parameters, currentOperand, macroName, currentOperand);
				EnsureValidPositionParameter(currentOperand, currentOperand);
				parameters.Add(CreatePositionParameter(currentOperand, macroName));
			}

			// Проверить корректность ключевых параметров
			if (firstKeyParameterIdx >= 0)
			{
				for (int i = firstKeyParameterIdx; i < operands.Count(); i++)
				{
					var currentOperand = operandsArray[i];
                    var parameterParts = ParseKeyParameter(currentOperand);
                    var parameterName = parameterParts.Key;
                    var defaultValue = parameterParts.Value;

                    EnsureUniqueParameter(parameters, parameterName, macroName, currentOperand);
                    EnsureValidKeyParameter(parameterName, defaultValue, currentOperand);
                    parameters.Add(CreateKeyParameter(parameterName, macroName, defaultValue));
                }
			}

			return parameters;
		}
	}
}
