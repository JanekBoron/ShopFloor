using System.Net;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using static ShopFloor.Api.IntegrationTests.TestApi;

namespace ShopFloor.Api.IntegrationTests;

/// <summary>Requests that ASP.NET Core rejects before an endpoint runs.</summary>
public class BadRequestTests(ShopFloorApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/api/work-orders?status=Unknown")]
    [InlineData("/api/lines/01a213dc-fe63-76bd-8395-8192823b7bbb/oee")]
    [InlineData("/api/lines/01a213dc-fe63-76bd-8395-8192823b7bbb/oee/shifts/2026-01-15/Evening")]
    [InlineData("/api/lines/01a213dc-fe63-76bd-8395-8192823b7bbb/oee/shifts/2026-13-45/Morning")]
    public async Task Missing_or_unreadable_parameter_returns_bad_request(string path)
    {
        await AssertBadRequestAsync(await _client.GetAsync(path, Ct));
    }

    [Fact]
    public async Task Malformed_json_returns_bad_request()
    {
        using var body = new StringContent("{ not json", Encoding.UTF8, "application/json");

        await AssertBadRequestAsync(await _client.PostAsync("/api/lines", body, Ct));
    }

    private static async Task AssertBadRequestAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(400, (await response.ReadAsync<ProblemDetails>()).Status);
    }
}
