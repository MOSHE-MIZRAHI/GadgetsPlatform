using Gadgets.Host.Bubbles;
using Gadgets.Sdk.Services;

namespace Gadgets.Host.Services;

/// <summary>מאפשר לגאדג'ט להסתיר את שאר הבועות (מצב מצגת, מצב ריכוז).</summary>
internal sealed class BubblesService(BubbleManager manager) : IBubblesService
{
    public void HideOthers(string? keepInstanceId) => manager.HideOthers(keepInstanceId);
    public bool OthersHidden => manager.OthersHidden;
}
