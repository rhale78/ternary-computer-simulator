using System.Globalization;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Web;

/// <summary>
/// Keeps the compiler from taking over the computer: a few sources at a time, each only for so long, and none for a
/// browser that is gone. What a single source may ask for is limited in the compiler itself.
/// </summary>
/// <param name="patience">After this time a source is given up.</param>
internal sealed class CompileQueue(TimeSpan patience)
{
    /// <summary>Characters of one source. The largest one of the system has 31,000.</summary>
    public const int MaxSource = 1_000_000;

    /// <summary>A source at the limits of the compiler takes some 100 megabytes; the others wait.</summary>
    private const int AtOnce = 2;

    private readonly SemaphoreSlim _places = new SemaphoreSlim(AtOnce);

    public async Task<CompileResult> Run(CompileRequest request, string library, SharedFolder share, CancellationToken aborted)
    {
        if (request.Source.Length > MaxSource)
        {
            throw ApiException.Bad(string.Create(CultureInfo.InvariantCulture, $"The source has more than {MaxSource:N0} characters. Split it into several files and use tern cc."));
        }
        await _places.WaitAsync(aborted);
        try
        {
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(aborted);
            stop.CancelAfter(patience);
            return await Task.Run(() => CompileApi.Compile(request, library, share, stop.Token), stop.Token);
        }
        catch (OperationCanceledException) when (!aborted.IsCancellationRequested)
        {
            string time = patience.TotalSeconds == 1 ? "1 second" : patience.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " seconds";
            string message = $"compiling took longer than {time} and was given up; split long functions, or use tern cc with --time";
            return new CompileResult(false, [new DiagnosticDto(request.Name, 0, message, true)], "", [], 0, null);
        }
        finally
        {
            _places.Release();
        }
    }
}
