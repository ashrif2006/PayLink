namespace PayLink.Api.Modules.Fraud;

/// <summary>Builds the chain from the handlers in the order they are registered.</summary>
public static class FraudChain
{
    public static IFraudCheckHandler? Build(IEnumerable<IFraudCheckHandler> handlers)
    {
        IFraudCheckHandler? head = null;
        IFraudCheckHandler? tail = null;

        foreach (var handler in handlers)
        {
            if (head is null)
            {
                head = handler;
                tail = handler;
                continue;
            }

            tail = tail!.SetNext(handler);
        }

        return head;
    }
}
