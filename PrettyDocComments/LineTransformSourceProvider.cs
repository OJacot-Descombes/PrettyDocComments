using Microsoft;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.OLE.Interop;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text.Differencing;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Formatting;
using Microsoft.VisualStudio.Text.Outlining;
using Microsoft.VisualStudio.TextManager.Interop;
using Microsoft.VisualStudio.Utilities;
using PrettyDocComments.CustomOptions;
using PrettyDocComments.Services;
using System.ComponentModel.Composition;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace PrettyDocComments;

/// <summary>
/// Provides a <see cref="LineTransformSource"/> for each supported editor view and passes it an
/// <see cref="Adornment"/>, so that doc comments can be properly sized and rendered.
/// </summary>
[Export(typeof(ILineTransformSourceProvider))]
[ContentType("text")]
[TextViewRole(PredefinedTextViewRoles.Document)]
[TextViewRole(PredefinedTextViewRoles.EmbeddedPeekTextView)]
[TextViewRole(PredefinedTextViewRoles.PreviewTextView)]
[Name("PrettyDocCommentsLineTransformSourceProvider")]
internal sealed class LineTransformSourceProvider : ILineTransformSourceProvider
{
    private static readonly Regex _cSharpDocCommentRecognizer = new(@"^\s*(///)([^/]|$)", RegexOptions.Compiled);
    private static readonly Regex _visualBasicDocCommentRecognizer = new(@"^\s*(''')([^/]|$)", RegexOptions.Compiled);

    // Lazy text-manager registration to avoid UI-thread COM calls in MEF constructor.
    private static readonly object _textManagerRegistrationLock = new();
    private static bool _textManagerEventsRegistered;

#pragma warning disable IDE0044, IDE0051, CS0649, CS0169 // Add readonly modifier, Remove unused private members.

    /// <summary>
    /// Defines the adornment layer for the adornment. This layer is ordered after the text layer in the Z-order.
    /// </summary>
    [Export(typeof(AdornmentLayerDefinition))]
    [Name("DocCommentImage")]
    [Order(After = PredefinedAdornmentLayers.Caret)]
    private AdornmentLayerDefinition _editorAdornmentLayer;

    [Import]
    private IVsFontsAndColorsInformationService _fontsAndColorsInformationService;

#pragma warning restore  IDE0044, IDE0051, CS0649, CS0169

    public ILineTransformSource Create(IWpfTextView view)
    {
        // Ensure we register with the VS text manager on the UI thread — but do that lazily so MEF construction remains free of UI affinity.
        EnsureTextManagerEventsRegistered();

        // From https://github.com/microsoft/VS-PPT/blob/master/src/SyntacticFisheye/SyntacticFisheyeLineTransformSourceProvider.cs
        if (view.Roles.Contains(DifferenceViewerRoles.LeftViewTextViewRole) ||
            view.Roles.Contains(DifferenceViewerRoles.RightViewTextViewRole) ||
            view.Roles.Contains("VSMERGEDEFAULT" /*MergeViewerRoles.VSMergeDefaultRole from TFS*/)) {
            // Don't use line transforms for diff views since it will cause them to become misaligned.
            // Also, we don't want to prettyfy doc comments in diff views.
            return null;
        }

        Regex docCommentRegex = view.TextBuffer.ContentType.TypeName switch {
            "CSharp" or "F#" or "FSharp" or "C" or "C/C++" => _cSharpDocCommentRecognizer,
            "Basic" or "VisualBasic" => _visualBasicDocCommentRecognizer,
            _ => null
        };

        if (docCommentRegex != null) {
            return new LineTransformSource(view, GetOutliningManager(view), docCommentRegex);
        }
        return null;
    }

    [SuppressMessage("Usage", "VSTHRD010:Invoke single-threaded types on Main thread", Justification = "<Pending>")]
    private IOutliningManager GetOutliningManager(IWpfTextView textView) =>
        ((IComponentModel)ServiceProvider.GlobalProvider.GetService(typeof(SComponentModel)))
            ?.GetService<IOutliningManagerService>()?.GetOutliningManager(textView);

    // We intentionally schedule a fire-and-forget JoinableTask here: registration is idempotent,
    // must run on the UI thread, and we don't want to block MEF creation or view creation.
    [SuppressMessage("Reliability", "VSSDK007:Await/join tasks created from ThreadHelper.JoinableTaskFactory.RunAsync",
        Justification = "This registration is fire-and-forget, idempotent and must not block MEF construction or Create(...). The task runs on the UI thread and only advises a COM event.")]
    private static void EnsureTextManagerEventsRegistered()
    {
        if (_textManagerEventsRegistered) return;

        lock (_textManagerRegistrationLock) {
            if (_textManagerEventsRegistered) return;

            // Mark as registered so subsequent callers don't schedule duplicate tasks.
            _textManagerEventsRegistered = true;

            // Schedule registration on the UI thread asynchronously and don't block callers.
            ThreadHelper.JoinableTaskFactory
                .RunAsync(async () => {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

                    var textManager = (IConnectionPointContainer)ServiceProvider.GlobalProvider.GetService(typeof(SVsTextManager));
                    Assumes.Present(textManager);
                    Guid interfaceGuid = typeof(IVsTextManagerEvents).GUID;
                    textManager.FindConnectionPoint(ref interfaceGuid, out var tmConnectionPoint);
                    tmConnectionPoint.Advise(new TextManagerEvents(), out _);
                })
                .FileAndForget(nameof(EnsureTextManagerEventsRegistered));
        }
    }
}