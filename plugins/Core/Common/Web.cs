using System.Net.Http;

namespace Gadgets.Plugins.Core.Common;

/// <summary>לקוח HTTP משותף לגאדג'טים (חיבור אחד לכל התוסף, זמן קצוב קצר).</summary>
internal static class Web
{
    public static readonly HttpClient Client = Create();

    private static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("GadgetsPlatform/1.0");
        return c;
    }
}
