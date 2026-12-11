using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using ClinicAppointmentSystem.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<ApplicationUser>  _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ApplicationDbContext          _db;
    private readonly IEventDispatcher            _dispatcher;
    private readonly IEmailVerificationService    _emailVerification;
    private readonly IEmailSender                _emailSender;
    private readonly IDevCodeStore               _devCodeStore;
    private readonly IHostEnvironment            _env;
    private readonly IRegistrationService        _registration;
    private readonly ILogger<AccountController>  _logger;

    public AccountController(
        UserManager<ApplicationUser>  userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext          db,
        IEventDispatcher            dispatcher,
        IEmailVerificationService   emailVerification,
        IEmailSender                emailSender,
        IDevCodeStore               devCodeStore,
        IHostEnvironment            env,
        IRegistrationService        registration,
        ILogger<AccountController>  logger)
    {
        _userManager       = userManager;
        _signInManager     = signInManager;
        _db                = db;
        _dispatcher        = dispatcher;
        _emailVerification = emailVerification;
        _emailSender       = emailSender;
        _devCodeStore      = devCodeStore;
        _env               = env;
        _registration      = registration;
        _logger            = logger;
    }

    // ── LOGIN ─────────────────────────────────────────────────────────────────

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        // If already logged in, redirect to dashboard
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToDashboard();

        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(ClinicHostingExtensions.AuthRateLimitPolicy)]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        if (!ModelState.IsValid) return View(model);

        // ── Step 1: find the user by email ────────────────────────────────────
        var user = await _userManager.FindByEmailAsync(model.Email);

        // If the user does not exist, fall through to the generic error.
        // Do NOT reveal that the email is not registered.

        // ── Step 2: verify the password WITHOUT issuing a cookie ───────────────
        // CheckPasswordSignInAsync returns Succeeded only when the password hash
        // matches. It does NOT set a cookie — we do that ourselves below only after
        // all checks pass.
        if (user != null)
        {
            var passwordCheck = await _signInManager.CheckPasswordSignInAsync(
                user, model.Password, lockoutOnFailure: true);

            if (passwordCheck.IsLockedOut)
            {
                ModelState.AddModelError(string.Empty,
                    "Account temporarily locked after too many failed attempts. Try again in 15 minutes.");
                return View(model);
            }

            if (!passwordCheck.Succeeded)
            {
                // Wrong password — generic message for ALL cases (unknown email,
                // deactivated, unconfirmed). Do not reveal account status.
                ModelState.AddModelError(string.Empty, "Invalid email or password.");
                return View(model);
            }

            // ── Step 3: password is correct. Now check account status ──────────
            // These checks run ONLY when the password is confirmed correct, so
            // an attacker cannot enumerate which emails are registered, deactivated,
            // or unconfirmed by trying wrong passwords.

            if (!user.IsActive)
            {
                ModelState.AddModelError(string.Empty,
                    "Your account has been deactivated. Please contact the clinic administrator.");
                return View(model);
            }

            if (!user.EmailConfirmed)
            {
                ModelState.AddModelError(string.Empty,
                    "Your account is not activated yet. Use 'Forgot password' to receive an activation link by e-mail.");
                ViewBag.UnconfirmedEmail = model.Email;
                return View(model);
            }

            // ── Step 4: all checks passed — issue the cookie and redirect ──────
            await _signInManager.SignInAsync(user, model.RememberMe);

            if (user.MustChangePassword) return RedirectToAction(nameof(ChangePassword));

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToDashboard();
        }

        // ── User not found: generic error ─────────────────────────────────────
        ModelState.AddModelError(string.Empty, "Invalid email or password.");
        return View(model);
    }

    // ── REGISTER (Patients only) ──────────────────────────────────────────────

    [HttpGet]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToDashboard();
        return View(new RegisterViewModel());
    }

    /// <summary>
    /// Step 1: validate and store a PENDING registration, then e-mail a six-digit code.
    /// No ApplicationUser exists until the code is verified (step 2).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(ClinicHostingExtensions.AuthRateLimitPolicy)]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var (ok, field, error, code) = await _registration.BeginAsync(model);
        if (!ok)
        {
            ModelState.AddModelError(field ?? string.Empty, error!);
            return View(model);
        }

        var sent = await _emailSender.SendVerificationEmailAsync(model.Email, $"{model.FirstName} {model.LastName}", code!);
        if (!sent)
        {
            if (_env.IsDevelopment()) _devCodeStore.Store(model.Email.Trim().ToLowerInvariant(), code!);
            else _logger.LogError("Verification e-mail could not be delivered to {Email}. Check Email:* settings.", model.Email);
            TempData["Error"] = _env.IsDevelopment()
                ? "E-mail is not configured; the code is shown below (Development only)."
                : "We could not send the verification e-mail right now. Please use 'Resend code' in a minute or contact the clinic.";
        }
        TempData["VerifyEmail"] = model.Email;
        return RedirectToAction(nameof(VerifyEmail));
    }

    [HttpGet]
    public IActionResult VerifyEmail(string? email)
    {
        email ??= TempData["VerifyEmail"] as string;
        if (string.IsNullOrEmpty(email)) return RedirectToAction(nameof(Register));
        if (_env.IsDevelopment())
        {
            var devCode = _devCodeStore.Retrieve(email.Trim().ToLowerInvariant());
            if (!string.IsNullOrEmpty(devCode)) ViewBag.DevCode = devCode;
        }
        return View(new VerifyEmailViewModel { Email = email });
    }

    /// <summary>Step 2: only a correct code creates the account.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(ClinicHostingExtensions.AuthRateLimitPolicy)]
    public async Task<IActionResult> VerifyEmail(VerifyEmailViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var (result, error, user) = await _registration.CompleteAsync(vm.Email, vm.Code);
        switch (result)
        {
            case CodeVerificationResult.Valid:
                _devCodeStore.Clear(vm.Email.Trim().ToLowerInvariant());
                await _dispatcher.DispatchAsync(new UserRegisteredEvent
                {
                    UserId = user!.Id, FullName = user.FullName, Email = user.Email!, RequiresEmailConfirmation = false
                });
                await _dispatcher.DispatchAsync(new UserEmailConfirmedEvent { UserId = user.Id, FullName = user.FullName, Email = user.Email! });
                return View("EmailConfirmed");
            case CodeVerificationResult.Expired:
                ModelState.AddModelError(string.Empty, "This code has expired. Please request a new one."); break;
            case CodeVerificationResult.Locked:
                ModelState.AddModelError(string.Empty, "Too many wrong attempts. Please request a new code."); break;
            case CodeVerificationResult.Invalid when error != null:
                ModelState.AddModelError(string.Empty, error); break;
            case CodeVerificationResult.Invalid:
                ModelState.AddModelError(string.Empty, "Invalid code. Please check and try again."); break;
            default:
                ModelState.AddModelError(string.Empty, "Invalid or expired verification code. Register again if the problem continues."); break;
        }
        if (_env.IsDevelopment())
        {
            var devCode = _devCodeStore.Retrieve(vm.Email.Trim().ToLowerInvariant());
            if (!string.IsNullOrEmpty(devCode)) ViewBag.DevCode = devCode;
        }
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(ClinicHostingExtensions.AuthRateLimitPolicy)]
    public async Task<IActionResult> ResendCode(string email)
    {
        TempData["VerifyEmail"] = email;
        var (ok, error, code, name) = await _registration.ResendAsync(email ?? string.Empty);
        if (!ok) { TempData["Error"] = error; return RedirectToAction(nameof(VerifyEmail)); }
        if (code != null)
        {
            var sent = await _emailSender.SendVerificationEmailAsync(email!, name ?? email!, code);
            if (!sent && _env.IsDevelopment()) _devCodeStore.Store(email!.Trim().ToLowerInvariant(), code);
        }
        TempData["Success"] = "If a registration is waiting for this email, a new code has been sent.";
        return RedirectToAction(nameof(VerifyEmail));
    }

    // ── PASSWORD RESET / CHANGE ────────────────────────────────────────────────

    [HttpGet]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(ClinicHostingExtensions.AuthRateLimitPolicy)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var user = await _userManager.FindByEmailAsync(vm.Email.Trim());
        if (user != null && user.IsActive)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var link = Url.Action(nameof(ResetPassword), "Account", new { email = user.Email, token }, Request.Scheme)!;
            var sent = await _emailSender.SendPasswordLinkEmailAsync(user.Email!, user.FullName, link, isActivation: false);
            if (!sent)
            {
                _logger.LogError("Password reset e-mail could not be delivered to {Email}.", user.Email);
                if (_env.IsDevelopment()) _logger.LogWarning("DEV ONLY reset link: {Link}", link);
            }
        }
        // identical response whether or not the account exists (no account enumeration)
        return View("ForgotPasswordConfirmation");
    }

    [HttpGet]
    public IActionResult ResetPassword(string? email, string? token)
    {
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(token)) return RedirectToAction(nameof(ForgotPassword));
        return View(new ResetPasswordViewModel { Email = email, Token = token });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(ClinicHostingExtensions.AuthRateLimitPolicy)]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var user = await _userManager.FindByEmailAsync(vm.Email.Trim());
        var generic = "This link is invalid or has expired. Please request a new one.";
        if (user == null || !user.IsActive) { ModelState.AddModelError(string.Empty, generic); return View(vm); }

        var result = await _userManager.ResetPasswordAsync(user, vm.Token, vm.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors)
                ModelState.AddModelError(string.Empty, e.Code == nameof(IdentityErrorDescriber.InvalidToken) ? generic : e.Description);
            return View(vm);
        }
        // Receiving the link by e-mail proves ownership of the address (also activates staff/walk-in accounts).
        user.EmailConfirmed = true;
        user.MustChangePassword = false;
        user.UpdatedAt = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);
        await _userManager.ResetAccessFailedCountAsync(user);
        TempData["Success"] = "Your password has been set. You can now sign in.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet, Authorize]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost, Authorize, ValidateAntiForgeryToken]
    [EnableRateLimiting(ClinicHostingExtensions.AuthRateLimitPolicy)]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Forbid();
        var result = await _userManager.ChangePasswordAsync(user, vm.CurrentPassword, vm.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            return View(vm);
        }
        user.MustChangePassword = false;
        user.UpdatedAt = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);
        await _signInManager.RefreshSignInAsync(user);   // new security stamp + claims (flag cleared)
        TempData["Success"] = "Your password has been changed.";
        return RedirectToDashboard();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }

    // ── ACCESS DENIED ─────────────────────────────────────────────────────────

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }

    // ── EDIT OWN PROFILE (Patient only) ──────────────────────────────────────
    // A patient may edit only their own data.  Role, email, and password are
    // NOT editable from this form — they are admin-only or separate actions.

    [HttpGet]
    [Authorize(Roles = "Patient")]
    public async Task<IActionResult> EditProfile()
    {
        var user    = await _userManager.GetUserAsync(User);
        if (user == null) return Forbid();

        var profile = await _db.PatientProfiles
            .FirstOrDefaultAsync(p => p.UserId == user.Id);
        if (profile == null) return Forbid();

        var vm = new EditProfileViewModel
        {
            FirstName             = user.FirstName,
            MiddleName            = user.MiddleName,
            LastName              = user.LastName,
            DateOfBirth           = user.DateOfBirth,
            Gender                = user.Gender,
            PhoneNumber            = user.PhoneNumber,
            Address               = profile.Address,
            BloodType             = profile.BloodType,
            Allergies             = profile.Allergies,
            ChronicConditions     = profile.ChronicConditions,
            CurrentMedications    = profile.CurrentMedications,
            EmergencyContactName  = profile.EmergencyContactName,
            EmergencyContactRelationship = profile.EmergencyContactRelationship,
            EmergencyContactPhone = profile.EmergencyContactPhone
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Patient")]
    public async Task<IActionResult> EditProfile(EditProfileViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Forbid();

        // Load the patient profile — server-side ownership: only the logged-in
        // patient's own profile is modified (no id parameter accepted from input).
        var profile = await _db.PatientProfiles
            .FirstOrDefaultAsync(p => p.UserId == user.Id);
        if (profile == null) return Forbid();

        // Update ApplicationUser fields
        var phone = ClinicAppointmentSystem.ViewModels.Account.InputPatterns.NormalizePhone(vm.PhoneNumber);
        if (!string.IsNullOrEmpty(phone) && await _db.Users.AnyAsync(u => u.PhoneNumber == phone && u.Id != user.Id))
        {
            ModelState.AddModelError(nameof(vm.PhoneNumber), "This phone number is already registered to another account.");
            return View(vm);
        }
        vm.PhoneNumber = string.IsNullOrEmpty(phone) ? null : phone;

        user.FirstName   = vm.FirstName;
        user.MiddleName  = vm.MiddleName;
        user.LastName    = vm.LastName;
        user.DateOfBirth = vm.DateOfBirth;
        user.Gender      = vm.Gender;
        user.PhoneNumber = vm.PhoneNumber;
        user.UpdatedAt   = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        // Update PatientProfile fields
        profile.Address                      = vm.Address;
        profile.BloodType                    = vm.BloodType;
        profile.Allergies                    = vm.Allergies;
        profile.ChronicConditions            = vm.ChronicConditions;
        profile.CurrentMedications           = vm.CurrentMedications;
        profile.EmergencyContactName         = vm.EmergencyContactName;
        profile.EmergencyContactRelationship = vm.EmergencyContactRelationship;
        profile.EmergencyContactPhone        = vm.EmergencyContactPhone;
        profile.UpdatedAt                   = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        TempData["Success"] = "Your profile has been updated.";
        return RedirectToAction("Index", "Patient");
    }

    // ── HELPER ────────────────────────────────────────────────────────────────

    private IActionResult RedirectToDashboard()
    {
        if (User.IsInRole(SeedData.AdminRole))
            return RedirectToAction("Index", "Admin");
        if (User.IsInRole(SeedData.DoctorRole))
            return RedirectToAction("Index", "Doctor");
        if (User.IsInRole(SeedData.ReceptionistRole))
            return RedirectToAction("Index", "Receptionist");
        if (User.IsInRole(SeedData.TriageNurseRole))
            return RedirectToAction("Index", "TriageNurse");
        return RedirectToAction("Index", "Patient");
    }
}
