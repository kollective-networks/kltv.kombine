/*---------------------------------------------------------------------------------------------------------

	Kombine Build Engine

	(C) Kollective Networks 2026

---------------------------------------------------------------------------------------------------------*/

namespace Kltv.Kombine.Api {

	/// <summary>
	/// A child script run by KombineCapture: how it ended and what it printed, kept instead of shown.
	/// </summary>
	public sealed class KombineRun {

		/// <summary>The script that ran, as resolved.</summary>
		public string Script { get; }

		/// <summary>The action that ran.</summary>
		public string Action { get; }

		/// <summary>The exit code of the child: 0 when it succeeded.</summary>
		public int ExitCode { get; }

		/// <summary>
		/// True when the child succeeded (exit code 0). The exit code decides: a child whose action
		/// returns non-zero fails with no Error.
		/// </summary>
		public bool Succeeded { get { return ExitCode == 0; } }

		/// <summary>
		/// The reason when the child could not run or aborted (Engine.LastError after the run): not
		/// found, unresolved references, compile errors, a missing action, Msg.PrintAndAbort. None when
		/// it ran to the end, whatever its exit code.
		/// </summary>
		public ApiError Error { get; }

		/// <summary>How long the child ran.</summary>
		public TimeSpan Duration { get; }

		/// <summary>Every message the child printed, in order, as it would have reached the console.</summary>
		public IReadOnlyList<Msg.CapturedMessage> Messages { get; }

		/// <summary>What the child printed, as plain text, indented relative to the call.</summary>
		public string Output { get { return output ??= Msg.ToText(Messages); } }

		private string? output = null;

		internal KombineRun(string script, string action, int exitCode, ApiError error, IReadOnlyList<Msg.CapturedMessage> messages, TimeSpan duration) {
			Script = script;
			Action = action;
			ExitCode = exitCode;
			Error = error;
			Messages = messages;
			Duration = duration;
		}

		/// <summary>
		/// Shows the run as Kombine() would have shown it: what the child printed, with its colors, at
		/// the current indentation, then, when it failed, "Script execution returned error" with the
		/// exit code and the whole reason. The messages are not handed to Msg.OnMessage again, which
		/// received them while the child ran.
		/// </summary>
		public void Print() {
			Msg.Replay(Messages);
			if (!Succeeded)
				Statics.ReportChildFailure(Script, ExitCode, Error);
		}
	}
}
