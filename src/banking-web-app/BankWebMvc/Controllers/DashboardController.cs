using Microsoft.AspNetCore.Mvc;

namespace BankWebMvc.Controllers;

public class DashboardController : Controller
{
    [HttpGet]
    public IActionResult Index()
    {
        var userId = HttpContext.Session.GetInt32(AuthController.SessionUserId);
        if (userId is null) return RedirectToAction("Login", "Auth");

        ViewBag.UserId = userId.Value; // pass to Razor/JS
        return View();
    }
}
