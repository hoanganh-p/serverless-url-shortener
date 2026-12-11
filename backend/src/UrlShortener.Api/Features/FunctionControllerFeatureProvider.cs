using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace UrlShortener.Api.Features;

/// <summary>
/// Controls which controllers are loaded based on FUNCTION_GROUP env var.
/// Enables deploying separate Lambda functions for auth, url-management, redirect.
/// </summary>
public sealed class FunctionControllerFeatureProvider(string functionGroup) : IApplicationFeatureProvider<ControllerFeature>
{
    private static readonly IReadOnlyDictionary<string, string[]> ControllerGroups = new Dictionary<string, string[]>
    {
        ["auth"] = ["AuthController"],
        ["url-management"] = ["UrlController"],
        ["redirect"] = ["RedirectController"]
    };

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        if (functionGroup == "all")
        {
            return;
        }

        var allowedControllers = ControllerGroups[functionGroup];
        foreach (var controller in feature.Controllers.ToArray())
        {
            if (!allowedControllers.Contains(controller.Name))
            {
                feature.Controllers.Remove(controller);
            }
        }
    }
}