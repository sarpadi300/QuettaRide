using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

// Owned by one address picker. All calls and callbacks run on its UI context.
internal sealed class PlaceSearch(Func<string, CancellationToken, Task<JsonNode>> fetch,
    Action pending, Action<JsonArray> show, Action failed)
{
    CancellationTokenSource? active;
    string? requested;
    bool fetching, closed;

    public void Close()
    {
        closed = true;
        active?.Cancel();
    }

    public async Task Update(string text, bool immediate, bool suggestions)
    {
        var query = text.Trim();
        if (closed || (requested == query && (!immediate || fetching || active == null))) return;
        active?.Cancel();
        using var next = new CancellationTokenSource();
        active = next;
        requested = query;
        fetching = false;
        try
        {
            if (query.Length == 0 && !suggestions) { show(new JsonArray()); return; }
            pending();
            if (!immediate) await Task.Delay(160, next.Token);
            next.Token.ThrowIfCancellationRequested();
            fetching = true;
            var items = await fetch(query, next.Token);
            if (!next.IsCancellationRequested) show(items.AsArray());
        }
        catch (OperationCanceledException) when (next.IsCancellationRequested) { }
        catch (Exception) when (!next.IsCancellationRequested)
        {
            requested = null;
            failed();
        }
        catch (Exception) when (next.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(active, next)) { active = null; fetching = false; }
        }
    }
}
