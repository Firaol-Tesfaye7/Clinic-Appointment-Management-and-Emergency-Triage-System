using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using ClinicAppointmentSystem.ViewModels.Admin;
using ClinicAppointmentSystem.ViewModels.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Controllers;

/// <summary>
/// Admin-only management screens: dashboard, users, doctors, departments,
/// services, and reports.
/// Every POST is protected by [ValidateAntiForgeryToken] and a server-side
/// ownership check (admin cannot deactivate/demote themselves).
/// Every mutating action raises AdminActionPerformedEvent → audit log.
/// </summary>
[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly ApplicationDbContext          _db;
    private readonly IAppointmentService           _appointments;
    private readonly UserManager<ApplicationUser>  _userManager;
    private readonly IEventDispatcher              _dispatcher;
    private readonly IEmailSender                  _emailSender;

    public AdminController(
        ApplicationDbContext         db,
        IAppointmentService          appointments,
        UserManager<ApplicationUser> userManager,
        IEventDispatcher             dispatcher,
        IEmailSender                 emailSender)
    {
        _emailSender  = emailSender;
        _db           = db;
        _appointments = appointments;
        _userManager  = userManager;
        _dispatcher   = dispatcher;
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // DASHBOARD
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<IActionResult> Index()
    {
        ViewBag.TotalPatients     = await _db.PatientProfiles.CountAsync();
        ViewBag.TotalDoctors      = await _db.DoctorProfiles.CountAsync();
        ViewBag.TotalAppointments = await _db.Appointments.CountAsync();
        ViewBag.TotalSchedules    = await _db.DoctorSchedules.CountAsync();
        ViewBag.PendingSchedules   = await _db.DoctorSchedules
            .CountAsync(s => s.ApprovalStatus == ScheduleApprovalStatus.Pending);

        var upcoming = await _appointments.GetAllUpcomingAsync();
        return View(upcoming.Take(10).ToList());
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // USERS — list, activate/deactivate, change role
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<IActionResult> Users(string? search, string? role, int page = 1)
    {
        const int pageSize = 20;
        var query = _userManager.Users.AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(u =>
                u.FirstName.Contains(search) ||
                u.LastName.Contains(search)  ||
                (u.Email != null && u.Email.Contains(search)));

        // Filter by role requires a sub-query through UserRoles
        IQueryable<string> roleLimitedIds = null!;
        if (!string.IsNullOrWhiteSpace(role))
        {
            var roleObj = await _db.Roles.FirstOrDefaultAsync(r => r.Name == role);
            if (roleObj != null)
                roleLimitedIds = _db.UserRoles
                    .Where(ur => ur.RoleId == roleObj.Id)
                    .Select(ur => ur.UserId);
        }

        if (roleLimitedIds != null)
            query = query.Where(u => roleLimitedIds.Contains(u.Id));

        var total = await query.CountAsync();

        var users = await query
            .OrderBy(u => u.LastName).ThenBy(u => u.FirstName)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        // Resolve roles per user (N queries but N is small — max 20 per page)
        var rows = new List<UserListItemViewModel>();
        foreach (var u in users)
        {
            var roles = await _userManager.GetRolesAsync(u);
            rows.Add(new UserListItemViewModel
            {
                Id        = u.Id,
                FullName  = u.FullName,
                Email     = u.Email ?? "",
                Role      = string.Join(", ", roles),
                IsActive  = u.IsActive,
                CreatedAt = u.CreatedAt
            });
        }

        var vm = new UserListViewModel
        {
            Users      = rows,
            Search     = search,
            RoleFilter = role,
            Page       = page,
            TotalPages = (int)Math.Ceiling(total / (double)pageSize),
            PageSize   = pageSize
        };
        return View(vm);
    }

    private async Task EnsureNurseProfileAsync(string userId, string? license = null, int? departmentId = null, int years = 0)
    {
        var np = await _db.NurseProfiles.FirstOrDefaultAsync(n => n.UserId == userId);
        if (np == null)
            _db.NurseProfiles.Add(new NurseProfile { UserId = userId, LicenseNumber = license, DepartmentId = departmentId, YearsOfExperience = years,
                                                     Availability = NurseAvailabilityStatus.Unavailable, IsActive = true });
        else { np.IsActive = true; np.UpdatedAt = DateTime.UtcNow; }
        await _db.SaveChangesAsync();
    }

    // ── STAFF PROVISIONING (Receptionist / Triage Nurse / Administrator) ─────────
    [HttpGet]
    public async Task<IActionResult> CreateStaff()
    {
        ViewBag.Departments = await _db.Departments.Where(d => d.IsActive).OrderBy(d => d.Name).ToListAsync();
        return View(new CreateStaffViewModel());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateStaff(CreateStaffViewModel vm)
    {
        ViewBag.Departments = await _db.Departments.Where(d => d.IsActive).OrderBy(d => d.Name).ToListAsync();
        if (!new[] { "Receptionist", "TriageNurse", "Admin" }.Contains(vm.Role))
            ModelState.AddModelError(nameof(vm.Role), "Choose Receptionist, Triage Nurse or Administrator.");
        var phone = ClinicAppointmentSystem.ViewModels.Account.InputPatterns.NormalizePhone(vm.PhoneNumber);
        if (!ModelState.IsValid) return View(vm);
        if (await _userManager.FindByEmailAsync(vm.Email.Trim()) != null)
        { ModelState.AddModelError(nameof(vm.Email), "An account with this email already exists."); return View(vm); }
        if (await _db.Users.AnyAsync(u => u.PhoneNumber == phone))
        { ModelState.AddModelError(nameof(vm.PhoneNumber), "This phone number is already registered."); return View(vm); }

        var user = new ApplicationUser
        {
            UserName = vm.Email.Trim(), Email = vm.Email.Trim(), FirstName = vm.FirstName.Trim(), MiddleName = vm.MiddleName?.Trim(),
            LastName = vm.LastName.Trim(), PhoneNumber = phone, EmailConfirmed = false, IsActive = true, CreatedAt = DateTime.UtcNow
        };
        var random = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)) + "aA1!";
        var created = await _userManager.CreateAsync(user, random);
        if (!created.Succeeded)
        { foreach (var e in created.Errors) ModelState.AddModelError("", e.Description); return View(vm); }
        await _userManager.AddToRoleAsync(user, vm.Role);
        if (vm.Role == "TriageNurse") await EnsureNurseProfileAsync(user.Id, vm.LicenseNumber, vm.DepartmentId, vm.YearsOfExperience);

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var link = Url.Action("ResetPassword", "Account", new { email = user.Email, token }, Request.Scheme)!;
        var sent = await _emailSender.SendPasswordLinkEmailAsync(user.Email!, user.FullName, link, isActivation: true);

        var adminId = _userManager.GetUserId(User)!;
        var admin = await _userManager.FindByIdAsync(adminId);
        await _dispatcher.DispatchAsync(new AdminActionPerformedEvent
        {
            ActorUserId = adminId, ActorName = admin?.FullName ?? adminId, Action = "CreateStaff", EntityName = "ApplicationUser",
            EntityId = user.Id, Description = $"Staff account {user.FullName} ({user.Email}) created with role {vm.Role}."
        });
        TempData[sent ? "Success" : "Error"] = sent
            ? $"Account created. An activation e-mail was sent to {user.Email}; the user chooses their own password."
            : $"Account created, but the activation e-mail could not be sent. Ask {user.Email} to use 'Forgot your password?' on the sign-in page.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleUserActive(string userId)
    {
        var adminId = _userManager.GetUserId(User)!;
        if (userId == adminId)
        {
            TempData["Error"] = "You cannot deactivate your own account.";
            return RedirectToAction(nameof(Users));
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null) return NotFound();

        // Guard: do not deactivate the last admin.
        if (user.IsActive)   // only relevant when deactivating (IsActive → false)
        {
            var userRoles = await _userManager.GetRolesAsync(user);
            if (userRoles.Contains("Admin"))
            {
                var adminUsers = await _userManager.GetUsersInRoleAsync("Admin");
                var activeAdmins = adminUsers.Count(u => u.IsActive && u.Id != userId);
                if (activeAdmins == 0)
                {
                    TempData["Error"] = "Cannot deactivate the last active administrator.";
                    return RedirectToAction(nameof(Users));
                }
            }
        }

        user.IsActive  = !user.IsActive;
        user.UpdatedAt = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);
        // Rotate the security stamp so any live session for this user is
        // invalidated within the configured ValidationInterval (1 minute).
        await _userManager.UpdateSecurityStampAsync(user);

        var action = user.IsActive ? "ActivateUser" : "DeactivateUser";
        var admin  = await _userManager.FindByIdAsync(adminId);

        await _dispatcher.DispatchAsync(new AdminActionPerformedEvent
        {
            ActorUserId  = adminId,
            ActorName    = admin?.FullName ?? adminId,
            Action       = action,
            EntityName   = "ApplicationUser",
            EntityId     = userId,
            Description  = $"{user.FullName} ({user.Email}) was {(user.IsActive ? "activated" : "deactivated")}."
        });

        TempData["Success"] = $"User {(user.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> ChangeRole(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null) return NotFound();
        var roles = await _userManager.GetRolesAsync(user);
        return View(new ChangeRoleViewModel
        {
            UserId      = userId,
            FullName    = user.FullName,
            Email       = user.Email ?? "",
            CurrentRole = roles.FirstOrDefault() ?? ""
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeRole(ChangeRoleViewModel vm)
    {
        var adminId = _userManager.GetUserId(User)!;
        if (vm.UserId == adminId)
        {
            TempData["Error"] = "You cannot change your own role.";
            return RedirectToAction(nameof(Users));
        }

        var user = await _userManager.FindByIdAsync(vm.UserId);
        if (user == null) return NotFound();

        // Doctor and Patient need profile data that a role switch cannot create: use "Doctors" / patient registration.
        var allowedRoles = new[] { "Admin", "Receptionist", "TriageNurse" };
        if (!allowedRoles.Contains(vm.NewRole))
        {
            ModelState.AddModelError("NewRole", "Invalid role.");
            var roles = await _userManager.GetRolesAsync(user);
            vm.CurrentRole = roles.FirstOrDefault() ?? "";
            vm.FullName    = user.FullName;
            vm.Email       = user.Email ?? "";
            return View(vm);
        }

        // Guard: do not demote the last admin in the system.
        var currentRoles = await _userManager.GetRolesAsync(user);
        if (currentRoles.Contains("Admin") && vm.NewRole != "Admin")
        {
            var adminUsers  = await _userManager.GetUsersInRoleAsync("Admin");
            if (adminUsers.Count <= 1)
            {
                TempData["Error"] = "Cannot demote the last administrator. Create another admin first.";
                return RedirectToAction(nameof(Users));
            }
        }

        var existing = await _userManager.GetRolesAsync(user);
        if (existing.Contains("Patient") || existing.Contains("Doctor"))
        {
            TempData["Error"] = existing.Contains("Doctor")
                ? "Doctor accounts cannot be re-assigned a role. Deactivate the doctor on the Doctors page instead."
                : "Patient accounts cannot be converted to staff. Create a separate staff account.";
            return RedirectToAction(nameof(Users));
        }
        // Leaving the nurse role: refuse while the nurse still holds work, then retire the profile.
        if (existing.Contains("TriageNurse") && vm.NewRole != "TriageNurse")
        {
            var np = await _db.NurseProfiles.FirstOrDefaultAsync(n => n.UserId == user.Id);
            if (np != null)
            {
                var busy = await _db.NurseAssignments.AnyAsync(a => a.NurseProfileId == np.Id &&
                    (a.Status == NurseAssignmentStatus.Assigned || a.Status == NurseAssignmentStatus.Accepted || a.Status == NurseAssignmentStatus.AssessmentInProgress));
                if (busy) { TempData["Error"] = "This nurse still has unfinished triage assignments. Hand them over first."; return RedirectToAction(nameof(Users)); }
                np.IsActive = false; np.Availability = NurseAvailabilityStatus.Unavailable; np.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }
        }
        await _userManager.RemoveFromRolesAsync(user, existing);
        await _userManager.AddToRoleAsync(user, vm.NewRole);
        if (vm.NewRole == "TriageNurse") await EnsureNurseProfileAsync(user.Id);
        user.UpdatedAt = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);
        // Rotate stamp so the user's live session picks up the new role claims
        // within the configured ValidationInterval.
        await _userManager.UpdateSecurityStampAsync(user);

        var admin = await _userManager.FindByIdAsync(adminId);
        await _dispatcher.DispatchAsync(new AdminActionPerformedEvent
        {
            ActorUserId  = adminId,
            ActorName    = admin?.FullName ?? adminId,
            Action       = "ChangeRole",
            EntityName   = "ApplicationUser",
            EntityId     = vm.UserId,
            Description  = $"{user.FullName} ({user.Email}) role changed from '{string.Join(",", existing)}' to '{vm.NewRole}'."
        });

        TempData["Success"] = $"Role updated to {vm.NewRole}.";
        return RedirectToAction(nameof(Users));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // DOCTORS — list, create, edit, deactivate
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<IActionResult> Doctors()
    {
        var rows = await _db.DoctorProfiles
            .Include(d => d.User)
            .Include(d => d.Department)
            .Select(d => new DoctorListItemViewModel
            {
                DoctorProfileId  = d.Id,
                UserId           = d.UserId,
                FullName         = d.User.FirstName + " " + d.User.LastName,
                Email            = d.User.Email ?? "",
                Specialization   = d.Specialization,
                DepartmentName   = d.Department.Name,
                IsActive         = d.IsActive,
                AppointmentCount = d.Appointments.Count()
            })
            .OrderBy(d => d.FullName)
            .ToListAsync();

        return View(rows);
    }

    [HttpGet]
    public async Task<IActionResult> CreateDoctor()
    {
        var vm = new DoctorFormViewModel();
        await PopulateDepartmentList(vm);
        return View("DoctorForm", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateDoctor(DoctorFormViewModel vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Password))
            ModelState.AddModelError("Password", "Password is required when creating a new doctor.");

        if (!ModelState.IsValid) { await PopulateDepartmentList(vm); return View("DoctorForm", vm); }

        // Check email not already taken
        if (await _userManager.FindByEmailAsync(vm.Email) != null)
        {
            ModelState.AddModelError("Email", "This email is already registered.");
            await PopulateDepartmentList(vm);
            return View("DoctorForm", vm);
        }

        var user = new ApplicationUser
        {
            UserName       = vm.Email,
            Email          = vm.Email,
            FirstName      = vm.FirstName,
            LastName       = vm.LastName,
            DateOfBirth    = vm.DateOfBirth,
            Gender         = vm.Gender,
            EmailConfirmed = true,
            IsActive       = true,
            CreatedAt      = DateTime.UtcNow
        };

        var result = await _userManager.CreateAsync(user, vm.Password!);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            await PopulateDepartmentList(vm);
            return View("DoctorForm", vm);
        }

        await _userManager.AddToRoleAsync(user, SeedData.DoctorRole);

        _db.DoctorProfiles.Add(new DoctorProfile
        {
            UserId            = user.Id,
            Specialization    = vm.Specialization,
            LicenseNumber     = vm.LicenseNumber,
            YearsOfExperience = vm.YearsOfExperience,
            Bio               = vm.Bio,
            DepartmentId      = vm.DepartmentId,
            IsActive          = true,
            CreatedAt         = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        var adminId = _userManager.GetUserId(User)!;
        var admin   = await _userManager.FindByIdAsync(adminId);
        await _dispatcher.DispatchAsync(new AdminActionPerformedEvent
        {
            ActorUserId  = adminId,
            ActorName    = admin?.FullName ?? adminId,
            Action       = "CreateDoctor",
            EntityName   = "DoctorProfile",
            EntityId     = user.Id,
            Description  = $"Doctor account created: Dr. {user.FullName} ({user.Email}), {vm.Specialization}."
        });

        TempData["Success"] = $"Dr. {user.FullName} created successfully.";
        return RedirectToAction(nameof(Doctors));
    }

    [HttpGet]
    public async Task<IActionResult> EditDoctor(int id)
    {
        var profile = await _db.DoctorProfiles.Include(d => d.User).FirstOrDefaultAsync(d => d.Id == id);
        if (profile == null) return NotFound();

        var vm = new DoctorFormViewModel
        {
            DoctorProfileId   = profile.Id,
            UserId            = profile.UserId,
            Email             = profile.User.Email ?? "",
            FirstName         = profile.User.FirstName,
            LastName          = profile.User.LastName,
            DateOfBirth       = profile.User.DateOfBirth,
            Gender            = profile.User.Gender,
            Specialization    = profile.Specialization,
            LicenseNumber     = profile.LicenseNumber,
            YearsOfExperience = profile.YearsOfExperience,
            Bio               = profile.Bio,
            DepartmentId      = profile.DepartmentId
        };
        await PopulateDepartmentList(vm);
        return View("DoctorForm", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditDoctor(DoctorFormViewModel vm)
    {
        // Password is not required on edit
        ModelState.Remove("Password");
        if (!ModelState.IsValid) { await PopulateDepartmentList(vm); return View("DoctorForm", vm); }

        var profile = await _db.DoctorProfiles.Include(d => d.User)
            .FirstOrDefaultAsync(d => d.Id == vm.DoctorProfileId);
        if (profile == null) return NotFound();

        profile.User.FirstName   = vm.FirstName;
        profile.User.LastName    = vm.LastName;
        profile.User.DateOfBirth = vm.DateOfBirth;
        profile.User.Gender      = vm.Gender;
        profile.User.UpdatedAt   = DateTime.UtcNow;

        profile.Specialization    = vm.Specialization;
        profile.LicenseNumber     = vm.LicenseNumber;
        profile.YearsOfExperience = vm.YearsOfExperience;
        profile.Bio               = vm.Bio;
        profile.DepartmentId      = vm.DepartmentId;

        // Optionally change password if provided.
        // ResetPasswordAsync: generates a token, validates it, sets the new hash,
        // and internally calls UpdateSecurityStampAsync — so the doctor's live
        // session is invalidated within the configured ValidationInterval.
        if (!string.IsNullOrWhiteSpace(vm.Password))
        {
            var token  = await _userManager.GeneratePasswordResetTokenAsync(profile.User);
            var pwRes  = await _userManager.ResetPasswordAsync(profile.User, token, vm.Password);
            if (!pwRes.Succeeded)
            {
                foreach (var e in pwRes.Errors) ModelState.AddModelError("", e.Description);
                await PopulateDepartmentList(vm);
                return View("DoctorForm", vm);
            }
            // ResetPasswordAsync already persisted the new hash and stamp.
            // Fall through to UpdateAsync below to persist the profile field changes.
        }

        // Persist user field changes (FirstName, LastName, etc.).
        // Must come after ResetPasswordAsync so the stamp it wrote is not overwritten.
        await _userManager.UpdateAsync(profile.User);
        await _db.SaveChangesAsync();

        var adminId = _userManager.GetUserId(User)!;
        var admin   = await _userManager.FindByIdAsync(adminId);
        await _dispatcher.DispatchAsync(new AdminActionPerformedEvent
        {
            ActorUserId  = adminId,
            ActorName    = admin?.FullName ?? adminId,
            Action       = "EditDoctor",
            EntityName   = "DoctorProfile",
            EntityId     = vm.DoctorProfileId.ToString()!,
            Description  = $"Doctor profile updated: Dr. {profile.User.FullName} ({profile.User.Email})."
        });

        TempData["Success"] = "Doctor updated.";
        return RedirectToAction(nameof(Doctors));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleDoctorActive(int id)
    {
        var profile = await _db.DoctorProfiles.Include(d => d.User).FirstOrDefaultAsync(d => d.Id == id);
        if (profile == null) return NotFound();

        // When deactivating, count upcoming active appointments so staff are warned.
        if (profile.IsActive)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var upcomingCount = await _db.Appointments
                .Where(a => a.DoctorProfileId == id &&
                            (a.Status == AppointmentStatus.Pending ||
                             a.Status == AppointmentStatus.Confirmed) &&
                            a.DoctorSchedule.ScheduleDate >= today)
                .CountAsync();

            if (upcomingCount > 0)
                TempData["Warning"] =
                    $"Dr. {profile.User.FullName} has {upcomingCount} upcoming active appointment(s). " +
                    "Those patients have been left with a pending/confirmed appointment — " +
                    "please cancel or reassign them manually.";
        }

        profile.IsActive      = !profile.IsActive;
        profile.User.IsActive = profile.IsActive;
        profile.User.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _userManager.UpdateAsync(profile.User);
        await _userManager.UpdateSecurityStampAsync(profile.User);

        var adminId = _userManager.GetUserId(User)!;
        var admin   = await _userManager.FindByIdAsync(adminId);
        var action  = profile.IsActive ? "ActivateDoctor" : "DeactivateDoctor";
        await _dispatcher.DispatchAsync(new AdminActionPerformedEvent
        {
            ActorUserId  = adminId,
            ActorName    = admin?.FullName ?? adminId,
            Action       = action,
            EntityName   = "DoctorProfile",
            EntityId     = id.ToString(),
            Description  = $"Dr. {profile.User.FullName} {(profile.IsActive ? "activated" : "deactivated")}."
        });

        TempData["Success"] = $"Doctor {(profile.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Doctors));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // DEPARTMENTS
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<IActionResult> Departments()
    {
        var rows = await _db.Departments
            .Select(d => new DepartmentListItemViewModel
            {
                Id           = d.Id,
                Name         = d.Name,
                Description  = d.Description,
                IconClass    = d.IconClass,
                IsActive     = d.IsActive,
                DoctorCount  = d.Doctors.Count(),
                ServiceCount = d.Services.Count()
            })
            .OrderBy(d => d.Name)
            .ToListAsync();
        return View(rows);
    }

    [HttpGet]
    public IActionResult CreateDepartment() => View("DepartmentForm", new DepartmentFormViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateDepartment(DepartmentFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("DepartmentForm", vm);

        if (await _db.Departments.AnyAsync(d => d.Name == vm.Name))
        {
            ModelState.AddModelError("Name", "A department with this name already exists.");
            return View("DepartmentForm", vm);
        }

        var dept = new Department
        {
            Name        = vm.Name,
            Description = vm.Description,
            IconClass   = vm.IconClass,
            IsActive    = true,
            CreatedAt   = DateTime.UtcNow
        };
        _db.Departments.Add(dept);
        await _db.SaveChangesAsync();

        await RaiseAdminAction("CreateDepartment", "Department", dept.Id.ToString(),
            $"Department '{dept.Name}' created.");
        TempData["Success"] = $"Department '{dept.Name}' created.";
        return RedirectToAction(nameof(Departments));
    }

    [HttpGet]
    public async Task<IActionResult> EditDepartment(int id)
    {
        var dept = await _db.Departments.FindAsync(id);
        if (dept == null) return NotFound();
        return View("DepartmentForm", new DepartmentFormViewModel
        {
            Id          = id,
            Name        = dept.Name,
            Description = dept.Description,
            IconClass   = dept.IconClass
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditDepartment(DepartmentFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("DepartmentForm", vm);

        var dept = await _db.Departments.FindAsync(vm.Id);
        if (dept == null) return NotFound();

        if (await _db.Departments.AnyAsync(d => d.Name == vm.Name && d.Id != vm.Id))
        {
            ModelState.AddModelError("Name", "Another department already has this name.");
            return View("DepartmentForm", vm);
        }

        dept.Name        = vm.Name;
        dept.Description = vm.Description;
        dept.IconClass   = vm.IconClass;
        await _db.SaveChangesAsync();

        await RaiseAdminAction("EditDepartment", "Department", dept.Id.ToString(),
            $"Department '{dept.Name}' updated.");
        TempData["Success"] = "Department updated.";
        return RedirectToAction(nameof(Departments));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleDepartmentActive(int id)
    {
        var dept = await _db.Departments.FindAsync(id);
        if (dept == null) return NotFound();

        dept.IsActive = !dept.IsActive;
        await _db.SaveChangesAsync();

        await RaiseAdminAction(
            dept.IsActive ? "ActivateDepartment" : "DeactivateDepartment",
            "Department", id.ToString(),
            $"Department '{dept.Name}' {(dept.IsActive ? "activated" : "deactivated")}.");

        TempData["Success"] = $"Department {(dept.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Departments));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // MEDICAL SERVICES
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<IActionResult> Services()
    {
        var rows = await _db.MedicalServices
            .Include(s => s.Department)
            .Select(s => new ServiceListItemViewModel
            {
                Id               = s.Id,
                Name             = s.Name,
                Description      = s.Description,
                DepartmentName   = s.Department.Name,
                DurationMinutes  = s.DurationMinutes,
                Fee              = s.Fee,
                IsActive         = s.IsActive,
                AppointmentCount = s.Appointments.Count(),
                AssignedDoctorCount = s.DoctorAssignments.Count()
            })
            .OrderBy(s => s.DepartmentName).ThenBy(s => s.Name)
            .ToListAsync();
        return View(rows);
    }

    [HttpGet]
    public async Task<IActionResult> CreateService()
    {
        var vm = new ServiceFormViewModel();
        await PopulateServiceDeptList(vm);
        return View("ServiceForm", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateService(ServiceFormViewModel vm)
    {
        if (!ModelState.IsValid) { await PopulateServiceDeptList(vm); return View("ServiceForm", vm); }

        var svc = new MedicalService
        {
            Name            = vm.Name,
            Description     = vm.Description,
            DepartmentId    = vm.DepartmentId,
            DurationMinutes = vm.DurationMinutes,
            Fee             = vm.Fee,
            IsActive        = true,
            CreatedAt       = DateTime.UtcNow
        };
        _db.MedicalServices.Add(svc);
        await _db.SaveChangesAsync();

        await RaiseAdminAction("CreateService", "MedicalService", svc.Id.ToString(),
            $"Medical service '{svc.Name}' created.");
        TempData["Success"] = $"Service '{svc.Name}' created.";
        return RedirectToAction(nameof(Services));
    }

    [HttpGet]
    public async Task<IActionResult> EditService(int id)
    {
        var svc = await _db.MedicalServices.FindAsync(id);
        if (svc == null) return NotFound();
        var vm = new ServiceFormViewModel
        {
            Id              = id,
            Name            = svc.Name,
            Description     = svc.Description,
            DepartmentId    = svc.DepartmentId,
            DurationMinutes = svc.DurationMinutes,
            Fee             = svc.Fee
        };
        await PopulateServiceDeptList(vm);
        return View("ServiceForm", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditService(ServiceFormViewModel vm)
    {
        if (!ModelState.IsValid) { await PopulateServiceDeptList(vm); return View("ServiceForm", vm); }

        var svc = await _db.MedicalServices.FindAsync(vm.Id);
        if (svc == null) return NotFound();

        svc.Name            = vm.Name;
        svc.Description     = vm.Description;
        svc.DepartmentId    = vm.DepartmentId;
        svc.DurationMinutes = vm.DurationMinutes;
        // Per-service fee is no longer editable or charged: fees come only from the doctor/department consultation fee configuration.
        await _db.SaveChangesAsync();

        await RaiseAdminAction("EditService", "MedicalService", svc.Id.ToString(),
            $"Medical service '{svc.Name}' updated.");
        TempData["Success"] = "Service updated.";
        return RedirectToAction(nameof(Services));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleServiceActive(int id)
    {
        var svc = await _db.MedicalServices.FindAsync(id);
        if (svc == null) return NotFound();

        // Soft deactivate only — cannot hard-delete if appointments reference it
        svc.IsActive = !svc.IsActive;
        await _db.SaveChangesAsync();

        await RaiseAdminAction(
            svc.IsActive ? "ActivateService" : "DeactivateService",
            "MedicalService", id.ToString(),
            $"Service '{svc.Name}' {(svc.IsActive ? "activated" : "deactivated")}.");

        TempData["Success"] = $"Service {(svc.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(Services));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // DOCTOR SERVICE ASSIGNMENTS (doctor ↔ service, many-to-many)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// List of doctors with their assigned-service counts. Clicking a doctor
    /// opens the assignment editor.
    /// </summary>
    public async Task<IActionResult> DoctorServices()
    {
        var rows = await _db.DoctorProfiles
            .AsNoTracking()
            .Include(d => d.User)
            .Include(d => d.Department)
            .OrderBy(d => d.User.LastName).ThenBy(d => d.User.FirstName)
            .Select(d => new DoctorServiceListItemViewModel
            {
                DoctorProfileId        = d.Id,
                DoctorName            = "Dr. " + d.User.FirstName + " " + d.User.LastName,
                Specialization        = d.Specialization,
                DepartmentName        = d.Department.Name,
                IsActive              = d.IsActive,
                AssignedCount         = d.ServiceAssignments.Count,
                DepartmentServiceCount = d.Department.Services.Count(s => s.IsActive),
                AssignedSummary       = string.Join(", ",
                    d.ServiceAssignments
                        .Where(a => a.Service.IsActive)
                        .OrderBy(a => a.Service.Name)
                        .Select(a => a.Service.Name)
                        .Take(5))
            })
            .ToListAsync();

        return View(rows);
    }

    [HttpGet]
    public async Task<IActionResult> EditDoctorServices(int id)
    {
        var doctor = await _db.DoctorProfiles
            .AsNoTracking()
            .Include(d => d.User)
            .Include(d => d.Department)
            .FirstOrDefaultAsync(d => d.Id == id);
        if (doctor == null) return NotFound();

        var assigned = await _db.DoctorServiceAssignments
            .Where(a => a.DoctorProfileId == id)
            .Select(a => a.MedicalServiceId)
            .ToListAsync();
        var assignedSet = assigned.ToHashSet();

        // Only services of the doctor's own department can be assigned —
        // the (doctor, service) pair must share a department.
        var options = await _db.MedicalServices.AsNoTracking()
            .Where(s => s.DepartmentId == doctor.DepartmentId)
            .OrderBy(s => s.Name)
            .Select(s => new DoctorServiceOptionViewModel
            {
                MedicalServiceId = s.Id,
                Name             = s.Name,
                Description      = s.Description,
                DurationMinutes = s.DurationMinutes,
                IsActive         = s.IsActive,
                IsAssigned       = assignedSet.Contains(s.Id)
            })
            .ToListAsync();

        var vm = new DoctorServiceEditViewModel
        {
            DoctorProfileId = doctor.Id,
            DoctorName      = $"Dr. {doctor.User.FirstName} {doctor.User.LastName}",
            Specialization  = doctor.Specialization,
            DepartmentName  = doctor.Department.Name,
            Options         = options
        };
        return View(vm);
    }

    /// <summary>
    /// Replaces the doctor's whole assignment set. All submitted ids must be
    /// active-or-inactive services of the doctor's department; anything else is
    /// rejected. Removing a service does NOT affect existing appointments —
    /// it only blocks new bookings for that (doctor, service) pair.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditDoctorServices(int id, int[]? selectedServiceIds)
    {
        var doctor = await _db.DoctorProfiles
            .Include(d => d.User)
            .Include(d => d.Department)
            .FirstOrDefaultAsync(d => d.Id == id);
        if (doctor == null) return NotFound();

        selectedServiceIds ??= Array.Empty<int>();

        // Validate: every id must be a real service of the doctor's department.
        var validIds = await _db.MedicalServices
            .Where(s => s.DepartmentId == doctor.DepartmentId
                     && selectedServiceIds.Contains(s.Id))
            .Select(s => s.Id)
            .ToListAsync();
        if (validIds.Count != selectedServiceIds.Distinct().Count())
        {
            ModelState.AddModelError(string.Empty,
                "One or more selected services do not exist or do not belong to the doctor's department.");
            return await EditDoctorServices(id);
        }

        var userId = _userManager.GetUserId(User);

        // Replace the set atomically.
        var current = await _db.DoctorServiceAssignments
            .Where(a => a.DoctorProfileId == id)
            .ToListAsync();
        var currentIds  = current.Select(a => a.MedicalServiceId).ToHashSet();
        var targetIds   = validIds.ToHashSet();

        var removed = current.Where(a => !targetIds.Contains(a.MedicalServiceId)).ToList();
        var added   = targetIds.Where(sid => !currentIds.Contains(sid))
            .Select(sid => new DoctorServiceAssignment
            {
                DoctorProfileId  = id,
                MedicalServiceId = sid,
                AssignedByUserId = userId,
                CreatedAt        = DateTime.UtcNow
            })
            .ToList();

        _db.DoctorServiceAssignments.RemoveRange(removed);
        _db.DoctorServiceAssignments.AddRange(added);
        await _db.SaveChangesAsync();

        await RaiseAdminAction(
            "EditDoctorServices", "DoctorProfile", id.ToString(),
            $"Doctor '{doctor.User.FullName}' ({doctor.Department.Name}) now provides {targetIds.Count} service(s).");

        TempData["Success"] = $"Updated. {doctor.User.FullName} now provides {targetIds.Count} service(s).";
        return RedirectToAction(nameof(DoctorServices));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // CONSULTATION FEES
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<IActionResult> ConsultationFees()
    {
        var fees = await _db.ConsultationFeeConfigs
            .Include(c => c.Department)
            .Include(c => c.Doctor).ThenInclude(d => d!.User)
            .OrderBy(c => c.Department.Name)
            .ThenBy(c => c.Doctor != null ? c.Doctor.User.LastName : "")
            .ThenBy(c => c.AppointmentType)
            .Select(c => new ConsultationFeeListItemViewModel
            {
                Id             = c.Id,
                DepartmentName = c.Department.Name,
                DoctorName     = c.Doctor != null
                                 ? $"Dr. {c.Doctor.User.FirstName} {c.Doctor.User.LastName}"
                                 : null,
                AppointmentType = c.AppointmentType,
                Fee            = c.Fee,
                IsActive       = c.IsActive,
                CreatedAt      = c.CreatedAt
            })
            .ToListAsync();

        return View(fees);
    }

    [HttpGet]
    public async Task<IActionResult> CreateConsultationFee()
    {
        var vm = new ConsultationFeeFormViewModel();
        await PopulateFeeDepartmentLists(vm);
        return View("ConsultationFeeForm", vm);
    }

    /// <summary>One active fee per (department, doctor, appointment type); doctor must belong to the department; fee > 0.</summary>
    private async Task<string?> ValidateFeeAsync(ConsultationFeeFormViewModel vm, int? ignoreId)
    {
        if (vm.Fee <= 0) return "The fee must be greater than zero.";
        if (vm.Fee != Math.Round(vm.Fee, 2)) return "The fee can have at most 2 decimal places.";
        if (vm.DoctorProfileId.HasValue)
        {
            var ok = await _db.DoctorProfiles.AnyAsync(d => d.Id == vm.DoctorProfileId && d.DepartmentId == vm.DepartmentId);
            if (!ok) return "The selected doctor does not belong to the selected department.";
        }
        var dup = await _db.ConsultationFeeConfigs.AnyAsync(f => f.IsActive && f.DepartmentId == vm.DepartmentId
            && f.DoctorProfileId == vm.DoctorProfileId && f.AppointmentType == vm.AppointmentType && (ignoreId == null || f.Id != ignoreId));
        return dup ? "An active fee already exists for this department/doctor and appointment type. Edit or deactivate it instead." : null;
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateConsultationFee(ConsultationFeeFormViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            await PopulateFeeDepartmentLists(vm);
            return View("ConsultationFeeForm", vm);
        }

        var feeError = await ValidateFeeAsync(vm, null);
        if (feeError != null)
        {
            ModelState.AddModelError(string.Empty, feeError);
            await PopulateFeeDepartmentLists(vm);
            return View("ConsultationFeeForm", vm);
        }
        var adminId = _userManager.GetUserId(User)!;
        _db.ConsultationFeeConfigs.Add(new ConsultationFeeConfig
        {
            DepartmentId    = vm.DepartmentId,
            DoctorProfileId = vm.DoctorProfileId,
            AppointmentType = vm.AppointmentType,
            Fee             = vm.Fee,
            IsActive        = true,
            SetByUserId     = adminId,
            CreatedAt       = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        await RaiseAdminAction("CreateConsultationFee", "ConsultationFeeConfig", "0",
            $"Fee ETB {vm.Fee} created for {(vm.DoctorProfileId.HasValue ? "doctor" : "department")}.");
        TempData["Success"] = "Consultation fee created.";
        return RedirectToAction(nameof(ConsultationFees));
    }

    [HttpGet]
    public async Task<IActionResult> EditConsultationFee(int id)
    {
        var fee = await _db.ConsultationFeeConfigs.FindAsync(id);
        if (fee == null) return NotFound();

        var vm = new ConsultationFeeFormViewModel
        {
            Id              = fee.Id,
            DepartmentId    = fee.DepartmentId,
            DoctorProfileId = fee.DoctorProfileId,
            AppointmentType = fee.AppointmentType,
            Fee             = fee.Fee
        };
        await PopulateFeeDepartmentLists(vm);
        return View("ConsultationFeeForm", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditConsultationFee(ConsultationFeeFormViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            await PopulateFeeDepartmentLists(vm);
            return View("ConsultationFeeForm", vm);
        }

        var fee = await _db.ConsultationFeeConfigs.FindAsync(vm.Id);
        if (fee == null) return NotFound();

        var feeError = await ValidateFeeAsync(vm, vm.Id);
        if (feeError != null)
        {
            ModelState.AddModelError(string.Empty, feeError);
            await PopulateFeeDepartmentLists(vm);
            return View("ConsultationFeeForm", vm);
        }
        fee.DepartmentId    = vm.DepartmentId;
        fee.DoctorProfileId = vm.DoctorProfileId;
        fee.AppointmentType = vm.AppointmentType;
        fee.Fee             = vm.Fee;
        fee.UpdatedAt       = DateTime.UtcNow;
        fee.SetByUserId     = _userManager.GetUserId(User);
        await _db.SaveChangesAsync();

        await RaiseAdminAction("EditConsultationFee", "ConsultationFeeConfig", vm.Id.ToString(),
            $"Fee updated to ETB {vm.Fee}.");
        TempData["Success"] = "Consultation fee updated.";
        return RedirectToAction(nameof(ConsultationFees));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleConsultationFeeActive(int id)
    {
        var fee = await _db.ConsultationFeeConfigs.FindAsync(id);
        if (fee == null) return NotFound();

        if (!fee.IsActive && await _db.ConsultationFeeConfigs.AnyAsync(f => f.IsActive && f.Id != fee.Id
                && f.DepartmentId == fee.DepartmentId && f.DoctorProfileId == fee.DoctorProfileId && f.AppointmentType == fee.AppointmentType))
        {
            TempData["Error"] = "Another active fee already exists for this department/doctor and appointment type.";
            return RedirectToAction(nameof(ConsultationFees));
        }
        fee.IsActive  = !fee.IsActive;
        fee.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Fee {(fee.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(ConsultationFees));
    }

    // AJAX: get doctors for a department (used in the fee form)
    [HttpGet]
    public async Task<IActionResult> GetFeeDocsByDept(int departmentId)
    {
        var doctors = await _db.DoctorProfiles
            .Include(d => d.User)
            .Where(d => d.DepartmentId == departmentId && d.IsActive)
            .OrderBy(d => d.User.LastName)
            .Select(d => new { value = d.Id, text = $"Dr. {d.User.FirstName} {d.User.LastName}" })
            .ToListAsync();
        return Json(doctors);
    }

    private async Task PopulateFeeDepartmentLists(ConsultationFeeFormViewModel vm)
    {
        vm.DepartmentList = await _db.Departments
            .Where(d => d.IsActive).OrderBy(d => d.Name)
            .Select(d => new SelectListItem(d.Name, d.Id.ToString()))
            .ToListAsync();

        var deptId = vm.DepartmentId;
        vm.DoctorList = deptId == 0
            ? new List<SelectListItem>()
            : await _db.DoctorProfiles
                .Include(d => d.User)
                .Where(d => d.DepartmentId == deptId && d.IsActive)
                .OrderBy(d => d.User.LastName)
                .Select(d => new SelectListItem(
                    $"Dr. {d.User.FirstName} {d.User.LastName}",
                    d.Id.ToString()))
                .ToListAsync();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // PRIVATE HELPERS
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<IActionResult> Reports(DateTime? from, DateTime? to)
    {
        // Default: last 30 days
        var effectiveTo   = (to   ?? DateTime.Today).Date.AddDays(1).AddSeconds(-1);
        var effectiveFrom = (from ?? DateTime.Today.AddDays(-29)).Date;

        var fromDate = DateOnly.FromDateTime(effectiveFrom);
        var toDate   = DateOnly.FromDateTime(effectiveTo);

        // ── 1. Appointments by date and status ─────────────────────────────────
        // GroupBy runs in SQL; EF projects directly.
        var rawByDate = await _db.Appointments
            .Where(a => a.DoctorSchedule.ScheduleDate >= fromDate &&
                        a.DoctorSchedule.ScheduleDate <= toDate &&
                        (a.DoctorSchedule.ApprovalStatus == ScheduleApprovalStatus.Approved
                         || a.DoctorSchedule.ApprovalStatus == ScheduleApprovalStatus.AutoApproved))
            .GroupBy(a => a.DoctorSchedule.ScheduleDate)
            .Select(g => new
            {
                Date      = g.Key,
                Pending   = g.Count(a => a.Status == AppointmentStatus.Pending),
                Confirmed = g.Count(a => a.Status == AppointmentStatus.Confirmed),
                CheckedIn = g.Count(a => a.Status == AppointmentStatus.CheckedIn),
                Completed = g.Count(a => a.Status == AppointmentStatus.Completed),
                Cancelled = g.Count(a => a.Status == AppointmentStatus.Cancelled),
                NoShow    = g.Count(a => a.Status == AppointmentStatus.NoShow)
            })
            .OrderBy(r => r.Date)
            .ToListAsync();

        var byDate = rawByDate.Select(r => new AppointmentsByDateRow
        {
            Date      = r.Date,
            Pending   = r.Pending,
            Confirmed = r.Confirmed,
            CheckedIn = r.CheckedIn,
            Completed = r.Completed,
            Cancelled = r.Cancelled,
            NoShow    = r.NoShow
        }).ToList();

        // ── 2. Appointments per doctor ──────────────────────────────────────────
        var byDoctor = await _db.Appointments
            .Where(a => a.DoctorSchedule.ScheduleDate >= fromDate &&
                        a.DoctorSchedule.ScheduleDate <= toDate &&
                        (a.DoctorSchedule.ApprovalStatus == ScheduleApprovalStatus.Approved
                         || a.DoctorSchedule.ApprovalStatus == ScheduleApprovalStatus.AutoApproved))
            .GroupBy(a => new { a.DoctorProfileId, a.Doctor.User.FirstName, a.Doctor.User.LastName, a.Doctor.Specialization })
            .Select(g => new AppointmentsByDoctorRow
            {
                DoctorName     = "Dr. " + g.Key.FirstName + " " + g.Key.LastName,
                Specialization = g.Key.Specialization,
                Total          = g.Count(),
                Completed      = g.Count(a => a.Status == AppointmentStatus.Completed),
                NoShow         = g.Count(a => a.Status == AppointmentStatus.NoShow),
                Cancelled      = g.Count(a => a.Status == AppointmentStatus.Cancelled)
            })
            .OrderByDescending(r => r.Total)
            .ToListAsync();

        // ── 3. Triage cases by priority ─────────────────────────────────────────
        var byPriority = await _db.TriageCases
            .Where(t => t.ArrivedAt >= effectiveFrom && t.ArrivedAt <= effectiveTo)
            .GroupBy(t => t.AssignedPriority)
            .Select(g => new TriageByPriorityRow
            {
                Priority = g.Key.ToString(),
                Count    = g.Count()
            })
            .OrderBy(r => r.Priority)
            .ToListAsync();

        // ── 4. Average triage wait (arrival → attended) — computed in SQL ─────
        // EF.Functions.DateDiffMinute translates to SQL Server DATEDIFF(minute,...).
        // AverageAsync runs the AVG() aggregate in SQL — nothing is loaded into memory.
        // Returns null when no cases with AttendedAt exist in the period.
        double? avgWait = await _db.TriageCases
            .Where(t => t.ArrivedAt >= effectiveFrom &&
                        t.ArrivedAt <= effectiveTo   &&
                        t.AttendedAt != null)
            .AverageAsync(t => (double?)EF.Functions.DateDiffMinute(
                t.ArrivedAt, t.AttendedAt!.Value));

        // ── 5. Summary totals ───────────────────────────────────────────────────
        var totalNoShows = byDate.Sum(r => r.NoShow);
        var totalCancel  = byDate.Sum(r => r.Cancelled);

        var vm = new ReportsViewModel
        {
            Filter = new ReportsFilterViewModel
            {
                From = effectiveFrom,
                To   = effectiveTo.Date
            },
            AppointmentsByDate   = byDate,
            AppointmentsByDoctor = byDoctor,
            TriageByPriority     = byPriority,
            AvgTriageWaitMinutes = avgWait,
            TotalNoShows         = totalNoShows,
            TotalCancellations   = totalCancel
        };

        return View(vm);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // BANK ACCOUNTS
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<IActionResult> BankAccounts()
    {
        var accounts = await _db.BankAccounts
            .OrderBy(b => b.BankName)
            .ToListAsync();
        return View(accounts);
    }

    [HttpGet]
    public IActionResult CreateBankAccount() =>
        View("BankAccountForm", new BankAccount());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateBankAccount(BankAccount vm)
    {
        if (!ModelState.IsValid) return View("BankAccountForm", vm);

        vm.Id              = 0;
        vm.IsActive        = true;
        vm.CreatedByUserId = _userManager.GetUserId(User);
        vm.CreatedAt       = DateTime.UtcNow;

        _db.BankAccounts.Add(vm);
        await _db.SaveChangesAsync();

        await RaiseAdminAction("CreateBankAccount", "BankAccount", vm.Id.ToString(),
            $"Bank account '{vm.BankName} — {vm.AccountNumber}' created.");
        TempData["Success"] = $"Bank account '{vm.BankName}' created.";
        return RedirectToAction(nameof(BankAccounts));
    }

    [HttpGet]
    public async Task<IActionResult> EditBankAccount(int id)
    {
        var account = await _db.BankAccounts.FindAsync(id);
        if (account == null) return NotFound();
        return View("BankAccountForm", account);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditBankAccount(BankAccount vm)
    {
        if (!ModelState.IsValid) return View("BankAccountForm", vm);

        var account = await _db.BankAccounts.FindAsync(vm.Id);
        if (account == null) return NotFound();

        account.BankName           = vm.BankName;
        account.AccountHolderName  = vm.AccountHolderName;
        account.AccountNumber      = vm.AccountNumber;
        account.BranchName         = vm.BranchName;
        account.PaymentInstructions = vm.PaymentInstructions;
        account.UpdatedAt          = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await RaiseAdminAction("EditBankAccount", "BankAccount", vm.Id.ToString(),
            $"Bank account '{account.BankName}' updated.");
        TempData["Success"] = "Bank account updated.";
        return RedirectToAction(nameof(BankAccounts));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleBankAccountActive(int id)
    {
        var account = await _db.BankAccounts.FindAsync(id);
        if (account == null) return NotFound();

        account.IsActive  = !account.IsActive;
        account.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await RaiseAdminAction(
            account.IsActive ? "ActivateBankAccount" : "DeactivateBankAccount",
            "BankAccount", id.ToString(),
            $"Bank account '{account.BankName}' {(account.IsActive ? "activated" : "deactivated")}.");

        TempData["Success"] = $"Bank account {(account.IsActive ? "activated" : "deactivated")}.";
        return RedirectToAction(nameof(BankAccounts));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // HELPERS
    // ═══════════════════════════════════════════════════════════════════════════

    private async Task PopulateDepartmentList(DoctorFormViewModel vm)
    {
        vm.DepartmentList = await _db.Departments
            .Where(d => d.IsActive).OrderBy(d => d.Name)
            .Select(d => new SelectListItem(d.Name, d.Id.ToString()))
            .ToListAsync();
    }

    private async Task PopulateServiceDeptList(ServiceFormViewModel vm)
    {
        vm.DepartmentList = await _db.Departments
            .Where(d => d.IsActive).OrderBy(d => d.Name)
            .Select(d => new SelectListItem(d.Name, d.Id.ToString()))
            .ToListAsync();
    }

    /// <summary>Fires AdminActionPerformedEvent using the current admin user.</summary>
    private async Task RaiseAdminAction(string action, string entityName, string entityId, string description)
    {
        var adminId = _userManager.GetUserId(User)!;
        var admin   = await _userManager.FindByIdAsync(adminId);
        await _dispatcher.DispatchAsync(new AdminActionPerformedEvent
        {
            ActorUserId  = adminId,
            ActorName    = admin?.FullName ?? adminId,
            Action       = action,
            EntityName   = entityName,
            EntityId     = entityId,
            Description  = description
        });
    }
}
