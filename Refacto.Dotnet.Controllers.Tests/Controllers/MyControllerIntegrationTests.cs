using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Refacto.DotNet.Controllers.Database.Context;
using Refacto.DotNet.Controllers.Dtos.Product;
using Refacto.DotNet.Controllers.Entities;
using Refacto.DotNet.Controllers.Services;

namespace Refacto.Dotnet.Controllers.Tests.Controllers
{
    [Collection("Sequential")]
    public class MyControllerIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
    {

        private readonly WebApplicationFactory<Program> _factory;
        private readonly AppDbContext _context;
        private readonly Mock<INotificationService> _mockNotificationService;

        public MyControllerIntegrationTests(WebApplicationFactory<Program> factory)
        {
            _mockNotificationService = new Mock<INotificationService>();

            _factory = factory.WithWebHostBuilder(builder =>
            {
                _ = builder.ConfigureServices(services =>
                {
                    _ = services.AddSingleton(_mockNotificationService.Object);

                    ServiceDescriptor? descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
                    if (descriptor != null)
                    {
                        _ = services.Remove(descriptor);
                    }

                    // Add ApplicationDbContext using an in-memory database for testing
                    _ = services.AddDbContext<AppDbContext>(options =>
                    {
                        _ = options.UseInMemoryDatabase($"InMemoryDbForTesting-{GetType()}");
                    });

                    ServiceProvider sp = services.BuildServiceProvider();
                });
            });

            IServiceScope scope = _factory.Services.CreateScope();
            _context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            _context.Database.EnsureDeleted();
            _context.Database.EnsureCreated();
        }

        [Fact]
        public async Task ProcessOrderShouldReturn()
        {
            //Arrange
            HttpClient client = _factory.CreateClient();

            List<Product> allProducts = CreateProducts();
            long orderId = SaveOrderAndProducts(allProducts);

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);


            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);

            Order? resultOrder = await _context.Orders.FindAsync(orderId);
            Assert.Equal(resultOrder!.Id, orderId);

            Dictionary<string, int> stocks = await _context.Products.ToDictionaryAsync(p => p.Name!, p => p.Available);
            Assert.Equal(29, stocks["USB Cable"]);
            Assert.Equal(0, stocks["USB Dongle"]);
            Assert.Equal(29, stocks["Butter"]);
            Assert.Equal(0, stocks["Milk"]);
            Assert.Equal(29, stocks["Watermelon"]);
            Assert.Equal(30, stocks["Grapes"]);

            DateTime milkExpiryDate = allProducts.Single(p => p.Name == "Milk").ExpiryDate!.Value;
            _mockNotificationService.Verify(n => n.SendDelayNotification(10, "USB Dongle"), Times.Once);
            _mockNotificationService.Verify(n => n.SendExpirationNotification("Milk", milkExpiryDate), Times.Once);
            _mockNotificationService.Verify(n => n.SendOutOfStockNotification("Grapes"), Times.Once);
            _mockNotificationService.VerifyNoOtherCalls();
        }


        [Fact]
        public async Task OrderWithoutProductsShouldSucceeds()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();

            long orderId = SaveOrderAndProducts(new List<Product>());

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            _mockNotificationService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task UnknownOrderShouldThrowInternalServerError()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            long orderId = 123;

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        }

        [Fact]
        public async Task NormalInSockShouldBeSoldAndStockDecremented()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product normalProduct = new Product { LeadTime = 15, Available = 30, Type = "NORMAL", Name = "USB Cable" };
            long orderId = SaveOrderAndProducts(new List<Product>() { normalProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);
            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            Product? persistedProduct = await GetPersistedProductByName(normalProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(29, persistedProduct.Available);
            _mockNotificationService.VerifyNoOtherCalls();
        }



        [Fact]
        public async Task NormalOutOfOtockShouldAnnouncesADelay()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product normalProduct = new Product { LeadTime = 15, Available = 0, Type = "NORMAL", Name = "USB Cable" };
            long orderId = SaveOrderAndProducts(new List<Product>() { normalProduct });
            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            Product? persistedProduct = await GetPersistedProductByName(normalProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(0, persistedProduct.Available);
            _mockNotificationService.Verify(n => n.SendDelayNotification(normalProduct.LeadTime, normalProduct.Name), Times.Once);
        }

        [Fact]
        public async Task NormalOutOfStockWithoutLeadTimeShoulSucceedWitoutAnyNotification()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product normalProduct = new Product { LeadTime = 0, Available = 0, Type = "NORMAL", Name = "USB Cable" };
            long orderId = SaveOrderAndProducts(new List<Product>() { normalProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(normalProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(0, persistedProduct.Available);
            _mockNotificationService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SeasonalInSeasonAndInStockShouldBeSoldAndStockDecremented()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product seasonalProduct = new Product { LeadTime = 15, Available = 30, Type = "SEASONAL", Name = "Watermelon", SeasonStartDate = DateTime.Now.AddDays(-2), SeasonEndDate = DateTime.Now.AddDays(58) };
            long orderId = SaveOrderAndProducts(new List<Product>() { seasonalProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(seasonalProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(29, persistedProduct.Available);
            _mockNotificationService.VerifyNoOtherCalls();
        }


        [Fact]
        public async Task SeasonalOutOfStockAndInSeasonShouldAnnouncesADelay()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product seasonalProduct = new Product { LeadTime = 15, Available = 0, Type = "SEASONAL", Name = "Watermelon", SeasonStartDate = DateTime.Now.AddDays(-2), SeasonEndDate = DateTime.Now.AddDays(58) };
            long orderId = SaveOrderAndProducts(new List<Product>() { seasonalProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(seasonalProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(0, persistedProduct.Available);
            _mockNotificationService.Verify(n => n.SendDelayNotification(seasonalProduct.LeadTime, seasonalProduct.Name), Times.Once);
        }


        [Fact]
        public async Task SeasonalBeforeSeasonShouldNotifyOutOfStockAndStockIsKeeped()
        {

            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product seasonalProduct = new Product { LeadTime = 15, Available = 30, Type = "SEASONAL", Name = "Watermelon", SeasonStartDate = DateTime.Now.AddDays(22), SeasonEndDate = DateTime.Now.AddDays(58) };
            long orderId = SaveOrderAndProducts(new List<Product>() { seasonalProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(seasonalProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(30, persistedProduct.Available);
            _mockNotificationService.Verify(n => n.SendOutOfStockNotification(seasonalProduct.Name), Times.Once);

        }

        [Fact]
        public async Task SeasonalAfterSeasonShouldNotifyOutOfStockAndStockBecomeZero()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product seasonalProduct = new Product { LeadTime = 15, Available = 30, Type = "SEASONAL", Name = "Watermelon", SeasonStartDate = DateTime.Now.AddDays(-22), SeasonEndDate = DateTime.Now.AddDays(-8) };
            long orderId = SaveOrderAndProducts(new List<Product>() { seasonalProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT

            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(seasonalProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(0, persistedProduct.Available);
            _mockNotificationService.Verify(n => n.SendOutOfStockNotification(seasonalProduct.Name), Times.Once);
        }


        [Fact]
        public async Task SeasonalOutOfStockAndDelayOutOfSeasonShouldNotifyOutOfStock()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product seasonalProduct = new Product { LeadTime = 15, Available = 0, Type = "SEASONAL", Name = "Watermelon", SeasonStartDate = DateTime.Now.AddDays(-22), SeasonEndDate = DateTime.Now.AddDays(5) };
            long orderId = SaveOrderAndProducts(new List<Product>() { seasonalProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(seasonalProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(0, persistedProduct.Available);
            _mockNotificationService.Verify(n => n.SendOutOfStockNotification(seasonalProduct.Name), Times.Once);
        }

        [Fact]
        public async Task ExpirableqNotExpiredShouldBeSoldAndStockDecremented()
        {

            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product experibaleProduct = new Product { LeadTime = 15, Available = 30, Type = "EXPIRABLE", Name = "Butter", ExpiryDate = DateTime.Now.AddDays(26) };
            long orderId = SaveOrderAndProducts(new List<Product>() { experibaleProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT

            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(experibaleProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(29, persistedProduct.Available);
            _mockNotificationService.VerifyNoOtherCalls();

        }

        [Theory]
        [InlineData(6, -2)] // expired
        [InlineData(0, 26)] // not expired but out of stock
        public async Task ExpirableThatCannotBeSoldShouldNotifyExpiration(int available, int expiresIn)
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product experibaleProduct = new Product { LeadTime = 15, Available = available, Type = "EXPIRABLE", Name = "Butter", ExpiryDate = DateTime.Now.AddDays(expiresIn) };
            long orderId = SaveOrderAndProducts(new List<Product>() { experibaleProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(experibaleProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(0, persistedProduct.Available);
            _mockNotificationService.Verify(n => n.SendExpirationNotification(experibaleProduct.Name, experibaleProduct.ExpiryDate!.Value), Times.Once);
        }

        [Theory]
        [InlineData("UNKNOWN")]
        [InlineData("normal")]
        [InlineData(null)]
        public async Task UnknownProductTypeShouldBeIgnored(string? type)
        {

            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product experibaleProduct = new Product { LeadTime = 15, Available = 30, Type = type, Name = "ProductName" };
            long orderId = SaveOrderAndProducts(new List<Product>() { experibaleProduct });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            _ = response.EnsureSuccessStatusCode();
            ProcessOrderResponse? body = await response.Content.ReadFromJsonAsync<ProcessOrderResponse>();
            Assert.Equal(orderId, body!.id);
            Product? persistedProduct = await GetPersistedProductByName(experibaleProduct.Name);
            Assert.NotNull(persistedProduct);
            Assert.Equal(30, persistedProduct.Available);
            _mockNotificationService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ProductsProcessedBeforeAFailureShouldStaySavedAndReturnInternalServerError()
        {
            //ARRANGE
            HttpClient client = _factory.CreateClient();
            Product validNormal = new() { LeadTime = 15, Available = 30, Type = "NORMAL", Name = "USB Cable" };
            Product expirableWithoutExpiryDate = new() { Type = "EXPIRABLE", Name = "ProductName", Available = 3 };

            long orderId = SaveOrderAndProducts(new List<Product>() { validNormal, expirableWithoutExpiryDate });

            //ACT
            HttpResponseMessage response = await client.PostAsync($"/orders/{orderId}/processOrder", null);

            //ASSERT
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Product? persistedValidProduct = await GetPersistedProductByName(validNormal.Name);
            Assert.NotNull(persistedValidProduct);
            Product? persistedExipirableProduct = await GetPersistedProductByName(expirableWithoutExpiryDate.Name);
            Assert.NotNull(persistedExipirableProduct);
            Assert.Equal(29, persistedValidProduct.Available);
            Assert.Equal(3, persistedExipirableProduct.Available);
            _mockNotificationService.VerifyNoOtherCalls();


        }

        private static Order CreateOrder(HashSet<Product> products)
        {
            return new Order { Items = products };
        }

        private static List<Product> CreateProducts()
        {
            return new List<Product>
            {
                new Product { LeadTime = 15, Available = 30, Type = "NORMAL", Name = "USB Cable" },
                new Product { LeadTime = 10, Available = 0, Type = "NORMAL", Name = "USB Dongle" },
                new Product { LeadTime = 15, Available = 30, Type = "EXPIRABLE", Name = "Butter", ExpiryDate = DateTime.Now.AddDays(26) },
                new Product { LeadTime = 90, Available = 6, Type = "EXPIRABLE", Name = "Milk", ExpiryDate = DateTime.Now.AddDays(-2) },
                new Product { LeadTime = 15, Available = 30, Type = "SEASONAL", Name = "Watermelon", SeasonStartDate = DateTime.Now.AddDays(-2), SeasonEndDate = DateTime.Now.AddDays(58) },
                new Product { LeadTime = 15, Available = 30, Type = "SEASONAL", Name = "Grapes", SeasonStartDate = DateTime.Now.AddDays(180), SeasonEndDate = DateTime.Now.AddDays(240) }
            };
        }


        private long SaveOrderAndProducts(List<Product> products)
        {
            Order order = CreateOrder(products.ToHashSet());
            _context.Products.AddRange(products);
            _ = _context.Orders.Add(order);
            _ = _context.SaveChanges();
            _context.ChangeTracker.Clear();
            return order.Id;
        }

        private async Task<Product?> GetPersistedProductByName(string productName)
        {
            return await _context.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Name!.Equals(productName));
        }

    }
}
