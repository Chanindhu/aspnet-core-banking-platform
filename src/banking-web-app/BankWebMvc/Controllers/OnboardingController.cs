using Microsoft.AspNetCore.Mvc;

namespace BankWebMvc.Controllers
{
    public class OnboardingController : Controller
    {
        [HttpGet]
        public IActionResult Index()
        {
            // Optional mini welcome page → also hide auth buttons
            ViewBag.HideAuthNav = true;
            return View();
        }

        // /Onboarding/Role  (if role=... is present we store & jump to Login)
        [HttpGet]
        public IActionResult Role(string? role)
        {
            // Hide auth buttons on the role selection page
            ViewBag.HideAuthNav = true;

            if (!string.IsNullOrWhiteSpace(role))
            {
                role = role.Equals("admin", StringComparison.OrdinalIgnoreCase) ? "Admin" : "User";
                HttpContext.Session.SetString("ExpectedRole", role);
                return RedirectToAction("Login", "Auth", new { role });
            }
            return View();
        }
    }
}
