using Microsoft.Extensions.Logging.Abstractions;
using Proton.Engine.Core.Interfaces;
using Proton.Engine.Core.Models.Trading;
using Proton.Engine.TradeExecution.Models;

namespace Proton.Engine.TradeExecution.Tests;

public class TradeExecutionServiceTests
{
    private sealed class DelayedOrderGateway(params string[] failingSymbols) : IOrderGateway
    {
        public async Task<OrderResult> CreateOrderAsync(TradeOrder order, CancellationToken cancellationToken = default)
        {
            // let the submit loop move past this order before the result is written
            await Task.Delay(50, cancellationToken);

            if (failingSymbols.Contains(order.Symbol))
                throw new InvalidOperationException($"rejected {order.Symbol}");

            return new OrderResult { OrderId = $"id-{order.Symbol}", Symbol = order.Symbol };
        }

        public Task<bool> CancelOrderAsync(string orderId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private static TradeExecutionService CreateService(IOrderGateway gateway) =>
        new(gateway, NullLogger<TradeExecutionService>.Instance);

    private static List<TradeOrder> CreateOrders(params string[] symbols) =>
        [.. symbols.Select(x => new TradeOrder { Symbol = x, Quantity = 1 })];

    [Fact]
    public async Task SubmitOrdersAsync_ConcurrentOrders_ResultsKeepSubmissionOrder()
    {
        TradeExecutionService service = CreateService(new DelayedOrderGateway());
        List<TradeOrder> orders = CreateOrders("AAPL", "TSLA", "NVDA", "META", "MSFT");

        ExecutionBatchResult batch = await service.SubmitOrdersAsync(orders);

        Assert.False(batch.HasFailures);
        Assert.Equal(orders.Select(x => x.Symbol), batch.Results.Select(x => x.Symbol));
    }

    [Fact]
    public async Task SubmitOrdersAsync_FailedOrder_ReportsItsOwnIndex()
    {
        TradeExecutionService service = CreateService(new DelayedOrderGateway("TSLA"));
        List<TradeOrder> orders = CreateOrders("AAPL", "TSLA", "NVDA");

        ExecutionBatchResult batch = await service.SubmitOrdersAsync(orders);

        ExecutionFailure failure = Assert.Single(batch.Failures);
        Assert.Equal(1, failure.Index);
        Assert.Equal("TSLA", failure.Symbol);
        Assert.Equal(["AAPL", "NVDA"], batch.Results.Select(x => x.Symbol));
    }
}
