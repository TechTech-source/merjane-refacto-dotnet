using Refacto.DotNet.Controllers.Application.Interfaces;
using Refacto.DotNet.Controllers.Domain.Entities;

namespace Refacto.DotNet.Controllers.Application.ProductHandlers
{
    public class SeasonalProductHandler(INotificationService notificationService):IProductHandler
    {
        public string ProductType => ProductTypes.Seasonal;

        public void Handel(Product product)
        {
            DateTime now = DateTime.Now;

            if (product.Available > 0 && IsInSeason(product, now.Date))
            {
                product.Available--;
            }
            else if (now.AddDays(product.LeadTime) > product.SeasonEndDate)
            {
                notificationService.SendOutOfStockNotification(product.Name!);
                product.Available = 0;
            }
            else if (product.SeasonStartDate > now)
            {
                notificationService.SendOutOfStockNotification(product.Name!);
            }
            else
            {
                notificationService.SendDelayNotification(product.LeadTime, product.Name!);
            }
        }

        private static bool IsInSeason(Product product, DateTime today) =>
                today > product.SeasonStartDate && today < product.SeasonEndDate;
    }
}
