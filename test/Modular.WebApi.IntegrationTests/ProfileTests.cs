using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modular.Notifications;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class ProfileTests : IClassFixture<ShopFactory>
{
    private static readonly object Address = new { street = "123 Main St", city = "Springfield", state = "IL", zip = "62704" };
    private static readonly object Profile = new { firstName = "Ana", lastName = "Doe", shippingAddress = Address };

    private readonly ShopFactory _factory;

    public ProfileTests(ShopFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("GET", "/api/my/profile")]
    [InlineData("PUT", "/api/my/profile")]
    public async Task TheProfile_NeedsATokenTheShopperPermissionAndASubjectThatIsAGuid(string method, string url)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(_factory.CreateShopClient(), method, url));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(_factory.CreateShopClient("customer:view"), method, url));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(_factory.CreateShopper(null), method, url));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(_factory.CreateShopper("not-a-guid"), method, url));
    }

    [Theory]
    [InlineData("/api/customers")]
    [InlineData("/api/customers/11111111-1111-1111-1111-111111111111")]
    [InlineData("/api/customers/id?id=11111111-1111-1111-1111-111111111111")]
    public async Task AShopper_CannotReadCustomers(string url)
    {
        HttpStatusCode status = await SendAsync(_factory.CreateShopper(Guid.NewGuid().ToString()), "GET", url);

        Assert.Equal(url.Contains("/id?", StringComparison.Ordinal) ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden, status);
        Assert.NotEqual(HttpStatusCode.OK, await SendAsync(_factory.CreateShopClient(), "GET", url));
    }

    [Fact]
    public async Task Operators_CannotCreateOrEditCustomers()
    {
        HttpClient operatorClient = _factory.CreateShopClient("customer:view", "customer:create", "customer:update");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, await SendAsync(operatorClient, "POST", "/api/customers"));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await SendAsync(operatorClient, "PUT", $"/api/customers/id?id={Guid.NewGuid()}"));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await SendAsync(operatorClient, "PUT", $"/api/customers/{Guid.NewGuid()}"));
    }

    [Fact]
    public async Task SavingTheAddressTwiceAtTheSameTime_LeavesOneCustomerWithTheIdFromTheToken()
    {
        Guid id = Guid.NewGuid();
        string email = $"{id:N}@example.test";
        HttpClient shopper = _factory.CreateShopper(id.ToString(), email);

        HttpResponseMessage[] responses = await Task.WhenAll(
            shopper.PutAsJsonAsync("/api/my/profile", Profile),
            shopper.PutAsJsonAsync("/api/my/profile", Profile));
        JsonElement list = await _factory.CreateShopClient("customer:view").GetFromJsonAsync<JsonElement>($"/api/customers?search={email}");

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(id, list.GetProperty("items")[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task EachShopper_SeesOnlyTheirOwnProfile_AndAnIdInTheRequestIsIgnored()
    {
        Guid id = Guid.NewGuid();
        Guid other = Guid.NewGuid();
        HttpClient shopper = _factory.CreateShopper(id.ToString(), "own@example.test");
        HttpClient otherShopper = _factory.CreateShopper(other.ToString());

        await shopper.PutAsJsonAsync($"/api/my/profile?customerId={other}",
            new { id = other, customerId = other, email = "forged@example.test", firstName = "Ana", lastName = "Doe", shippingAddress = Address });

        JsonElement own = await shopper.GetFromJsonAsync<JsonElement>("/api/my/profile");
        Assert.Equal("own@example.test", own.GetProperty("email").GetString());
        Assert.Equal("Springfield", own.GetProperty("shippingAddress").GetProperty("city").GetString());
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(otherShopper, "GET", $"/api/my/profile?customerId={id}"));
    }

    [Fact]
    public async Task ANewAccountWithTheSameEmail_CanSaveItsDetails()
    {
        string email = $"{Guid.NewGuid():N}@example.test";

        HttpResponseMessage first = await _factory.CreateShopper(Guid.NewGuid().ToString(), email).PutAsJsonAsync("/api/my/profile", Profile);
        HttpResponseMessage second = await _factory.CreateShopper(Guid.NewGuid().ToString(), email).PutAsJsonAsync("/api/my/profile", Profile);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
    }

    [Fact]
    public async Task ASavedProfile_ReachesTheCopyInNotifications()
    {
        Guid id = Guid.NewGuid();
        await _factory.CreateShopper(id.ToString(), $"{id:N}@example.test").PutAsJsonAsync("/api/my/profile", Profile);

        for (int attempt = 0; attempt < 120; attempt++)
        {
            await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();

            if (await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Customers
                .AnyAsync(c => c.Id == id && c.Email == $"{id:N}@example.test"))
            {
                return;
            }

            await Task.Delay(250);
        }

        Assert.Fail("The copy did not arrive in 30 seconds.");
    }

    [Fact]
    public async Task AnInvalidProfile_GivesProblemDetailsWithOneMessage()
    {
        HttpResponseMessage response = await _factory.CreateShopper(Guid.NewGuid().ToString())
            .PutAsJsonAsync("/api/my/profile", new { firstName = "Ana", lastName = "Doe" });
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("detail").GetString()));
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, string method, string url)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), url);

        if (method != "GET")
        {
            request.Content = JsonContent.Create(Profile);
        }

        return (await client.SendAsync(request)).StatusCode;
    }
}
