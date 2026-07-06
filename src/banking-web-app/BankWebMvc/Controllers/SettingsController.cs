using Microsoft.AspNetCore.Mvc;

namespace BankWebMvc.Controllers
{
    public class SettingsController : Controller
    {
        [HttpGet]
        public IActionResult Index()
        {
            var uid = HttpContext.Session.GetInt32(AuthController.SessionUserId);
            if (!uid.HasValue) return RedirectToAction("Login", "Auth");
            ViewBag.UserId = uid.Value;
            return View();
        }

        // SettingsController.cs
        [HttpPost]
        public IActionResult RefreshAvatar([FromForm] string? url, [FromForm] string? name)
        {
            if (!string.IsNullOrWhiteSpace(name))
                HttpContext.Session.SetString(AuthController.SessionUserName, name);

            HttpContext.Session.SetString(AuthController.SessionUserPhotoUrl, url ?? "");
            return Ok();
        }

    }
}
