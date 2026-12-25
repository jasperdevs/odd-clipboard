using System.Runtime.InteropServices;
using static OddClipboard.Platform.Mac.Apple;

namespace OddClipboard.Platform.Mac;

/// <summary>Reads the words in a picture with Vision, which is also what Live Text uses. It works without internet.</summary>
public static class PictureText
{
    private static readonly Lazy<bool> IsThere = new(() => NativeLibrary.TryLoad("/System/Library/Frameworks/Vision.framework/Vision", out _));

    public static string? Read(byte[] png) => !IsThere.Value ? null : Pool(() =>
    {
        nint request = Send(Send(Class("VNRecognizeTextRequest"), "alloc"), "init");
        nint handler = Send(Send(Class("VNImageRequestHandler"), "alloc"), "initWithData:options:", Data(png), Send(Class("NSDictionary"), "dictionary"));
        if (request == 0 || handler == 0)
            return null;
        try
        {
            Send(request, "setRecognitionLevel:", 0); // the exact one
            Send(request, "setUsesLanguageCorrection:", 1);
            if (Has(request, "setAutomaticallyDetectsLanguage:"))
                Send(request, "setAutomaticallyDetectsLanguage:", 1);
            // The answer is a BOOL, so only its last byte counts.
            if ((byte)Send(handler, "performRequests:error:", List([request]), 0) == 0)
                return null;
            var lines = Items(Send(request, "results"))
                .Select(found => Text(Send(Send(Send(found, "topCandidates:", 1), "firstObject"), "string")))
                .Where(line => !string.IsNullOrWhiteSpace(line));
            return string.Join('\n', lines);
        }
        finally
        {
            Send(handler, "release");
            Send(request, "release");
        }
    });
}
