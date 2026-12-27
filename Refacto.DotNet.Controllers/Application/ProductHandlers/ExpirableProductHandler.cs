using Refacto.DotNet.Controllers.Application.Interfaces;
using Refacto.DotNet.Controllers.Domain.Entities;

namespace Refacto.DotNet.Controllers.Application.ProductHandlers
{
    public class ExpirableProductHandler(INotificationService notificationService):IProductHandler
    {
        public string ProductType => ProductTypes.Expirable;

        public void Handel(Product product)
        {
            DateTime today = DateTime.Now;

            if (product.Available > 0 && product.ExpiryDate > today)
            {
                product.Available--;
            }
            else
            {
                notificationService.SendExpirationNotification(product.Name!, product.ExpiryDate!.Value);
                product.Available = 0;
            }
        }
    }
}
