using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace PubQuizCreator.Web.Pages
{
    [EnableRateLimiting(RateLimitPolicy)]
    public class LoginModel(IConfiguration configuration)
        : PageModel
    {
        #region Public Fields

        public const string RateLimitPolicy = "login";

        #endregion Public Fields

        #region Public Properties

        public string? Error { get; private set; }

        #endregion Public Properties

        #region Public Methods

        public IActionResult OnGet()
        {
            // Already logged in, redirect to app
            if (User.Identity?.IsAuthenticated == true)
            {
                return Redirect("/");
            }

            return Page();
        }

        public async Task<IActionResult> OnPostAsync(string username, string password, string? returnUrl)
        {
            var expectedUser = configuration["Auth:Username"];
            var expectedPass = configuration["Auth:Password"];

            if (string.IsNullOrWhiteSpace(expectedUser) || string.IsNullOrWhiteSpace(expectedPass))
            {
                Error = "Auth credentials not configured on server.";
                return Page();
            }

            // Both values are always compared, so the response time does not reveal which one was wrong
            var userMatches = IsEqual(username, expectedUser);
            var passMatches = IsEqual(password, expectedPass);

            if (!userMatches || !passMatches)
            {
                Error = "Invalid username or password.";
                return Page();
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, expectedUser),
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties { IsPersistent = true });

            // Only local targets are allowed, otherwise the login could redirect to a foreign site
            if (!string.IsNullOrEmpty(returnUrl)
                && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }

            return Redirect("/");
        }

        #endregion Public Methods

        #region Private Methods

        private static bool IsEqual(string? actual, string expected)
        {
            // Hashing first gives both sides the same length for the constant time comparison
            var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(actual ?? ""));
            var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));

            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }

        #endregion Private Methods
    }
}
