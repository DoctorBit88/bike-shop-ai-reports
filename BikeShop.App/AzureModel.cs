using System.ClientModel;
using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;

namespace BikeShop.App;

public static class AzureModel
{
    /// <exception cref="InvalidOperationException">A variable is not set.</exception>
    public static IChatClient FromEnvironment()
    {
        static string Read(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Set the environment variable {name}, or start the program with --demo.");

        return new AzureOpenAIClient(new Uri(Read("AZURE_OPENAI_ENDPOINT")), new ApiKeyCredential(Read("AZURE_OPENAI_API_KEY")))
            .GetChatClient(Read("AZURE_OPENAI_DEPLOYMENT"))
            .AsIChatClient();
    }
}
