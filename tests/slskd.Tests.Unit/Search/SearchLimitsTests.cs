namespace slskd.Tests.Unit.Search;

using slskd.Search;
using slskd.Search.API;
using Xunit;

/// <summary>
///     How much one search keeps: no cap on users unless one is configured, the file ceiling as configured, and a
///     request's own values over both. A cap on users keeps whoever answered first, so with an open port the client
///     library's own 250 ended searches in under a second.
/// </summary>
public class SearchLimitsTests
{
    [Fact]
    public void No_cap_on_users_unless_one_is_set()
    {
        var defaults = new Options.SearchesOptions().ToSearchDefaults();

        Assert.Equal(int.MaxValue, defaults.ResponseLimit);
        Assert.Equal(25000, defaults.FileLimit);
    }

    [Fact]
    public void Configured_limits_are_used()
    {
        var defaults = new Options.SearchesOptions { ResponseLimit = 1000, FileLimit = 50000 }.ToSearchDefaults();

        Assert.Equal(1000, defaults.ResponseLimit);
        Assert.Equal(50000, defaults.FileLimit);
    }

    [Fact]
    public void A_request_takes_the_configured_limits_where_it_names_none()
    {
        var options = new SearchRequest { SearchText = "x" }.ToSearchOptions(new Options.SearchesOptions().ToSearchDefaults());

        Assert.Equal(int.MaxValue, options.ResponseLimit);
        Assert.Equal(25000, options.FileLimit);
    }

    [Fact]
    public void A_request_s_own_limits_win()
    {
        var options = new SearchRequest { SearchText = "x", ResponseLimit = 10, FileLimit = 100 }
            .ToSearchOptions(new Options.SearchesOptions().ToSearchDefaults());

        Assert.Equal(10, options.ResponseLimit);
        Assert.Equal(100, options.FileLimit);
    }

    [Fact]
    public void Other_settings_keep_the_client_library_s_defaults()
    {
        var library = new Soulseek.SearchOptions();
        var defaults = new Options.SearchesOptions().ToSearchDefaults();

        Assert.Equal(library.SearchTimeout, defaults.SearchTimeout);
        Assert.Equal(library.FilterResponses, defaults.FilterResponses);
        Assert.Equal(library.MinimumResponseFileCount, defaults.MinimumResponseFileCount);
    }
}
