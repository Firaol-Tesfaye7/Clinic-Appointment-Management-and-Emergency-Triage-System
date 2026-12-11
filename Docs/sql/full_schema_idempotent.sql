IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] nvarchar(450) NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] nvarchar(450) NOT NULL,
        [FirstName] nvarchar(100) NOT NULL,
        [LastName] nvarchar(100) NOT NULL,
        [DateOfBirth] datetime2 NULL,
        [Gender] nvarchar(20) NULL,
        [ProfilePicturePath] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [IsActive] bit NOT NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [Departments] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [Description] nvarchar(1000) NULL,
        [IconClass] nvarchar(max) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Departments] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] nvarchar(450) NOT NULL,
        [RoleId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] nvarchar(450) NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] int NOT NULL IDENTITY,
        [Action] nvarchar(100) NOT NULL,
        [Description] nvarchar(1000) NOT NULL,
        [EntityName] nvarchar(100) NULL,
        [EntityId] nvarchar(50) NULL,
        [OldValues] nvarchar(max) NULL,
        [NewValues] nvarchar(max) NULL,
        [IpAddress] nvarchar(45) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UserId] nvarchar(450) NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AuditLogs_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [EmailVerificationCodes] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [CodeHash] nvarchar(128) NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [FailedAttempts] int NOT NULL,
        [IsUsed] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_EmailVerificationCodes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_EmailVerificationCodes_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [Notifications] (
        [Id] int NOT NULL IDENTITY,
        [Title] nvarchar(200) NOT NULL,
        [Message] nvarchar(1000) NOT NULL,
        [Type] int NOT NULL,
        [IsRead] bit NOT NULL,
        [ActionUrl] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ReadAt] datetime2 NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_Notifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Notifications_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [PatientProfiles] (
        [Id] int NOT NULL IDENTITY,
        [BloodType] nvarchar(5) NULL,
        [Allergies] nvarchar(500) NULL,
        [ChronicConditions] nvarchar(500) NULL,
        [EmergencyContactName] nvarchar(200) NULL,
        [EmergencyContactPhone] nvarchar(20) NULL,
        [Address] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_PatientProfiles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PatientProfiles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [DoctorProfiles] (
        [Id] int NOT NULL IDENTITY,
        [Specialization] nvarchar(200) NOT NULL,
        [Bio] nvarchar(max) NULL,
        [LicenseNumber] nvarchar(100) NULL,
        [YearsOfExperience] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UserId] nvarchar(450) NOT NULL,
        [DepartmentId] int NOT NULL,
        CONSTRAINT [PK_DoctorProfiles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorProfiles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_DoctorProfiles_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [MedicalServices] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [Description] nvarchar(max) NULL,
        [DurationMinutes] int NOT NULL,
        [Fee] decimal(10,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [DepartmentId] int NOT NULL,
        CONSTRAINT [PK_MedicalServices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MedicalServices_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [DoctorSchedules] (
        [Id] int NOT NULL IDENTITY,
        [ScheduleDate] date NOT NULL,
        [StartTime] time NOT NULL,
        [EndTime] time NOT NULL,
        [SlotDurationMinutes] int NOT NULL,
        [BufferMinutes] int NOT NULL,
        [IsAvailable] bit NOT NULL,
        [Notes] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [RowVersion] rowversion NULL,
        [ApprovalStatus] int NOT NULL,
        [RequestedByUserId] nvarchar(450) NULL,
        [ReviewedByUserId] nvarchar(450) NULL,
        [DeclineReason] nvarchar(500) NULL,
        [ReviewedAt] datetime2 NULL,
        [DoctorProfileId] int NOT NULL,
        CONSTRAINT [PK_DoctorSchedules] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorSchedules_DoctorProfiles_DoctorProfileId] FOREIGN KEY ([DoctorProfileId]) REFERENCES [DoctorProfiles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [TriageCases] (
        [Id] int NOT NULL IDENTITY,
        [CaseNumber] nvarchar(30) NOT NULL,
        [PatientProfileId] int NULL,
        [WalkInName] nvarchar(200) NULL,
        [WalkInAge] int NULL,
        [WalkInGender] nvarchar(20) NULL,
        [ChiefComplaint] nvarchar(500) NOT NULL,
        [Symptoms] nvarchar(2000) NOT NULL,
        [TemperatureCelsius] decimal(4,1) NULL,
        [PulseRate] int NULL,
        [BloodPressureSystolic] int NULL,
        [BloodPressureDiastolic] int NULL,
        [RespiratoryRate] int NULL,
        [OxygenSaturation] int NULL,
        [SuggestedPriority] int NOT NULL,
        [AssignedPriority] int NOT NULL,
        [IsOverridden] bit NOT NULL,
        [PriorityOverrideReason] nvarchar(max) NULL,
        [Status] int NOT NULL,
        [ArrivedAt] datetime2 NOT NULL,
        [AttendedAt] datetime2 NULL,
        [ClosedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [RowVersion] rowversion NULL,
        [SubmittedByUserId] nvarchar(max) NOT NULL,
        [AssignedDoctorProfileId] int NULL,
        CONSTRAINT [PK_TriageCases] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TriageCases_DoctorProfiles_AssignedDoctorProfileId] FOREIGN KEY ([AssignedDoctorProfileId]) REFERENCES [DoctorProfiles] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_TriageCases_PatientProfiles_PatientProfileId] FOREIGN KEY ([PatientProfileId]) REFERENCES [PatientProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE TABLE [Appointments] (
        [Id] int NOT NULL IDENTITY,
        [AppointmentNumber] nvarchar(30) NOT NULL,
        [Status] int NOT NULL,
        [ReasonForVisit] nvarchar(1000) NULL,
        [DoctorNotes] nvarchar(2000) NULL,
        [ReceptionistNotes] nvarchar(max) NULL,
        [CheckedInAt] datetime2 NULL,
        [CancellationReason] nvarchar(500) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [RowVersion] rowversion NULL,
        [PatientProfileId] int NOT NULL,
        [DoctorProfileId] int NOT NULL,
        [DoctorScheduleId] int NOT NULL,
        [StartTime] time NOT NULL,
        [EndTime] time NOT NULL,
        [MedicalServiceId] int NOT NULL,
        [CreatedByUserId] nvarchar(max) NOT NULL,
        [NeedsAttention] bit NOT NULL,
        [ScheduleChangeNote] nvarchar(max) NULL,
        [Reminder24hSentAt] datetime2 NULL,
        [Reminder1hSentAt] datetime2 NULL,
        CONSTRAINT [PK_Appointments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Appointments_StartTime_EndTime] CHECK ([StartTime] < [EndTime]),
        CONSTRAINT [FK_Appointments_DoctorProfiles_DoctorProfileId] FOREIGN KEY ([DoctorProfileId]) REFERENCES [DoctorProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Appointments_DoctorSchedules_DoctorScheduleId] FOREIGN KEY ([DoctorScheduleId]) REFERENCES [DoctorSchedules] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Appointments_MedicalServices_MedicalServiceId] FOREIGN KEY ([MedicalServiceId]) REFERENCES [MedicalServices] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Appointments_PatientProfiles_PatientProfileId] FOREIGN KEY ([PatientProfileId]) REFERENCES [PatientProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Appointments_AppointmentNumber] ON [Appointments] ([AppointmentNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_Appointments_DoctorProfileId] ON [Appointments] ([DoctorProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_Appointments_DoctorScheduleId] ON [Appointments] ([DoctorScheduleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_Appointments_MedicalServiceId] ON [Appointments] ([MedicalServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_Appointments_PatientProfileId] ON [Appointments] ([PatientProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_CreatedAt] ON [AuditLogs] ([CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EntityName_EntityId] ON [AuditLogs] ([EntityName], [EntityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_UserId] ON [AuditLogs] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Departments_Name] ON [Departments] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_DoctorProfiles_DepartmentId] ON [DoctorProfiles] ([DepartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DoctorProfiles_UserId] ON [DoctorProfiles] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_DoctorSchedules_ApprovalStatus] ON [DoctorSchedules] ([ApprovalStatus]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_DoctorSchedules_DoctorProfileId_Date_Active] ON [DoctorSchedules] ([DoctorProfileId], [ScheduleDate]) WHERE [ApprovalStatus] <> 2');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_EmailVerificationCodes_UserId_IsUsed] ON [EmailVerificationCodes] ([UserId], [IsUsed]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_MedicalServices_DepartmentId] ON [MedicalServices] ([DepartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_Notifications_UserId_IsRead] ON [Notifications] ([UserId], [IsRead]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PatientProfiles_UserId] ON [PatientProfiles] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_TriageCases_AssignedDoctorProfileId] ON [TriageCases] ([AssignedDoctorProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TriageCases_CaseNumber] ON [TriageCases] ([CaseNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    CREATE INDEX [IX_TriageCases_PatientProfileId] ON [TriageCases] ([PatientProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261103120134_InitialSchema'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261103120134_InitialSchema', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104172140_TriageOptionA'
)
BEGIN
    ALTER TABLE [TriageCases] ADD [ReassignedByUserId] nvarchar(450) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104172140_TriageOptionA'
)
BEGIN
    ALTER TABLE [TriageCases] ADD [ReassignedReason] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104172140_TriageOptionA'
)
BEGIN
    ALTER TABLE [TriageCases] ADD [TreatmentNotes] nvarchar(4000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104172140_TriageOptionA'
)
BEGIN
    CREATE TABLE [TriageVitalReadings] (
        [Id] int NOT NULL IDENTITY,
        [TriageCaseId] int NOT NULL,
        [TemperatureCelsius] decimal(4,1) NULL,
        [PulseRate] int NULL,
        [BloodPressureSystolic] int NULL,
        [BloodPressureDiastolic] int NULL,
        [RespiratoryRate] int NULL,
        [OxygenSaturation] int NULL,
        [ObservationNotes] nvarchar(2000) NULL,
        [RecordedAt] datetime2 NOT NULL,
        [RecordedByUserId] nvarchar(450) NOT NULL,
        [RecordedByName] nvarchar(200) NOT NULL,
        CONSTRAINT [PK_TriageVitalReadings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TriageVitalReadings_TriageCases_TriageCaseId] FOREIGN KEY ([TriageCaseId]) REFERENCES [TriageCases] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104172140_TriageOptionA'
)
BEGIN
    CREATE INDEX [IX_TriageVitalReadings_TriageCaseId_RecordedAt] ON [TriageVitalReadings] ([TriageCaseId], [RecordedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104172140_TriageOptionA'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261104172140_TriageOptionA', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    ALTER TABLE [TriageCases] ADD [AssessmentCompletedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    ALTER TABLE [TriageCases] ADD [AssignedNurseProfileId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    ALTER TABLE [TriageCases] ADD [NurseAcceptedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    CREATE TABLE [NurseProfiles] (
        [Id] int NOT NULL IDENTITY,
        [LicenseNumber] nvarchar(100) NULL,
        [DepartmentId] int NULL,
        [YearsOfExperience] int NOT NULL,
        [Bio] nvarchar(1000) NULL,
        [Availability] int NOT NULL,
        [MaxConcurrentCases] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_NurseProfiles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_NurseProfiles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_NurseProfiles_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    CREATE TABLE [NurseAssignments] (
        [Id] int NOT NULL IDENTITY,
        [TriageCaseId] int NOT NULL,
        [NurseProfileId] int NOT NULL,
        [Status] int NOT NULL,
        [AssignedByUserId] nvarchar(450) NOT NULL,
        [AssignedAt] datetime2 NOT NULL,
        [AcceptedAt] datetime2 NULL,
        [AssessmentCompletedAt] datetime2 NULL,
        [ReleasedAt] datetime2 NULL,
        [ReleaseReason] nvarchar(500) NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_NurseAssignments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_NurseAssignments_NurseProfiles_NurseProfileId] FOREIGN KEY ([NurseProfileId]) REFERENCES [NurseProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_NurseAssignments_TriageCases_TriageCaseId] FOREIGN KEY ([TriageCaseId]) REFERENCES [TriageCases] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    CREATE INDEX [IX_TriageCases_AssignedNurseProfileId] ON [TriageCases] ([AssignedNurseProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    CREATE INDEX [IX_NurseAssignments_NurseProfileId_Status] ON [NurseAssignments] ([NurseProfileId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    CREATE INDEX [IX_NurseAssignments_TriageCaseId] ON [NurseAssignments] ([TriageCaseId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    CREATE INDEX [IX_NurseProfiles_DepartmentId] ON [NurseProfiles] ([DepartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    CREATE UNIQUE INDEX [IX_NurseProfiles_UserId] ON [NurseProfiles] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    ALTER TABLE [TriageCases] ADD CONSTRAINT [FK_TriageCases_NurseProfiles_AssignedNurseProfileId] FOREIGN KEY ([AssignedNurseProfileId]) REFERENCES [NurseProfiles] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105130030_TriageNurseRole'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261105130030_TriageNurseRole', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105133310_NurseShiftManagement'
)
BEGIN
    ALTER TABLE [NurseAssignments] ADD [HandoverNotes] nvarchar(2000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105133310_NurseShiftManagement'
)
BEGIN
    ALTER TABLE [NurseAssignments] ADD [HandoverToNurseProfileId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105133310_NurseShiftManagement'
)
BEGIN
    CREATE TABLE [NurseShifts] (
        [Id] int NOT NULL IDENTITY,
        [NurseProfileId] int NOT NULL,
        [ExpectedStartTime] datetime2 NOT NULL,
        [ExpectedEndTime] datetime2 NOT NULL,
        [ActualStartTime] datetime2 NULL,
        [ActualEndTime] datetime2 NULL,
        [Status] int NOT NULL,
        [IsConfirmed] bit NOT NULL,
        [HandoverNotes] nvarchar(2000) NULL,
        [HandoverToNurseProfileId] int NULL,
        [RowVersion] rowversion NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_NurseShifts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_NurseShifts_NurseProfiles_NurseProfileId] FOREIGN KEY ([NurseProfileId]) REFERENCES [NurseProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105133310_NurseShiftManagement'
)
BEGIN
    CREATE INDEX [IX_NurseShifts_NurseProfileId_Status] ON [NurseShifts] ([NurseProfileId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105133310_NurseShiftManagement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261105133310_NurseShiftManagement', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105173924_RegistrationFormUpdate'
)
BEGIN
    ALTER TABLE [PatientProfiles] ADD [CurrentMedications] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105173924_RegistrationFormUpdate'
)
BEGIN
    ALTER TABLE [PatientProfiles] ADD [EmergencyContactRelationship] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105173924_RegistrationFormUpdate'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [MiddleName] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105173924_RegistrationFormUpdate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261105173924_RegistrationFormUpdate', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [AdditionalNotes] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [AllergyNotes] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [AppointmentType] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [CurrentMedications] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [DurationOfSymptoms] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [MedicalConditions] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [PreviousVisit] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [Symptoms] nvarchar(2000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105181521_AppointmentBookingEnhancement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261105181521_AppointmentBookingEnhancement', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    ALTER TABLE [Appointments] ADD [ConsultationFee] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    ALTER TABLE [Appointments] ADD [RejectionReason] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    ALTER TABLE [Appointments] ADD [ReviewedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    ALTER TABLE [Appointments] ADD [ReviewedByUserId] nvarchar(450) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    CREATE TABLE [AppointmentPayments] (
        [Id] int NOT NULL IDENTITY,
        [AppointmentId] int NOT NULL,
        [AmountCharged] decimal(10,2) NOT NULL,
        [AmountPaid] decimal(10,2) NOT NULL,
        [Method] int NOT NULL,
        [Status] int NOT NULL,
        [ReferenceNumber] nvarchar(100) NULL,
        [Notes] nvarchar(1000) NULL,
        [RecordedByUserId] nvarchar(450) NOT NULL,
        [RecordedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_AppointmentPayments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AppointmentPayments_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    CREATE TABLE [ConsultationFeeConfigs] (
        [Id] int NOT NULL IDENTITY,
        [DepartmentId] int NOT NULL,
        [DoctorProfileId] int NULL,
        [AppointmentType] int NOT NULL,
        [Fee] decimal(10,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [SetByUserId] nvarchar(450) NULL,
        CONSTRAINT [PK_ConsultationFeeConfigs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ConsultationFeeConfigs_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ConsultationFeeConfigs_DoctorProfiles_DoctorProfileId] FOREIGN KEY ([DoctorProfileId]) REFERENCES [DoctorProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    CREATE INDEX [IX_AppointmentPayments_AppointmentId] ON [AppointmentPayments] ([AppointmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    CREATE INDEX [IX_ConsultationFeeConfigs_DepartmentId] ON [ConsultationFeeConfigs] ([DepartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    CREATE INDEX [IX_ConsultationFeeConfigs_DoctorProfileId] ON [ConsultationFeeConfigs] ([DoctorProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106110330_ConsultationFeeAndApprovalWorkflow'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261106110330_ConsultationFeeAndApprovalWorkflow', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    DROP INDEX [IX_AppointmentPayments_AppointmentId] ON [AppointmentPayments];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[AppointmentPayments]') AND [c].[name] = N'ReferenceNumber');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [AppointmentPayments] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [AppointmentPayments] DROP COLUMN [ReferenceNumber];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    EXEC sp_rename N'[AppointmentPayments].[Method]', N'PaymentMethod', 'COLUMN';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    EXEC sp_rename N'[AppointmentPayments].[AmountCharged]', N'TotalFee', 'COLUMN';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [ConsultationFeeConfigs] ADD [PaymentMethod] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [Appointments] ADD [SelectedPaymentMethod] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [BankAccountId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [DepositAmount] decimal(10,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [DepositPaidAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [DepositRecordedByUserId] nvarchar(450) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [EvidenceFileName] nvarchar(260) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [EvidenceFilePath] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [IsDepositPaid] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [TransactionReference] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [VerificationNotes] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [VerifiedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [VerifiedByUserId] nvarchar(450) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    CREATE TABLE [BankAccounts] (
        [Id] int NOT NULL IDENTITY,
        [BankName] nvarchar(max) NOT NULL,
        [AccountHolderName] nvarchar(max) NOT NULL,
        [AccountNumber] nvarchar(max) NOT NULL,
        [BranchName] nvarchar(max) NULL,
        [PaymentInstructions] nvarchar(max) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [CreatedByUserId] nvarchar(max) NULL,
        CONSTRAINT [PK_BankAccounts] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    CREATE UNIQUE INDEX [IX_AppointmentPayments_AppointmentId] ON [AppointmentPayments] ([AppointmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    CREATE INDEX [IX_AppointmentPayments_BankAccountId] ON [AppointmentPayments] ([BankAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD CONSTRAINT [FK_AppointmentPayments_BankAccounts_BankAccountId] FOREIGN KEY ([BankAccountId]) REFERENCES [BankAccounts] ([Id]) ON DELETE SET NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261106160524_PaymentAndBankAccountManagement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261106160524_PaymentAndBankAccountManagement', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    CREATE SEQUENCE [PatientNumberSeq] START WITH 1 INCREMENT BY 1 NO CYCLE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    ALTER TABLE [PatientProfiles] ADD [PatientNumber] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    ALTER TABLE [NurseProfiles] ADD [RowVersion] rowversion NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[AspNetUsers]') AND [c].[name] = N'PhoneNumber');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [AspNetUsers] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [AspNetUsers] ALTER COLUMN [PhoneNumber] nvarchar(450) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [MustChangePassword] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [RowVersion] rowversion NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    CREATE TABLE [PendingRegistrations] (
        [Id] int NOT NULL IDENTITY,
        [NormalizedEmail] nvarchar(256) NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [FirstName] nvarchar(100) NOT NULL,
        [MiddleName] nvarchar(100) NOT NULL,
        [LastName] nvarchar(100) NOT NULL,
        [DateOfBirth] date NOT NULL,
        [Gender] nvarchar(20) NULL,
        [PhoneNumber] nvarchar(30) NOT NULL,
        [Address] nvarchar(300) NULL,
        [EmergencyContactName] nvarchar(100) NULL,
        [EmergencyContactRelationship] nvarchar(50) NULL,
        [EmergencyContactPhone] nvarchar(30) NULL,
        [BloodType] nvarchar(10) NULL,
        [Allergies] nvarchar(1000) NULL,
        [ChronicConditions] nvarchar(1000) NULL,
        [CurrentMedications] nvarchar(1000) NULL,
        [PasswordHash] nvarchar(max) NOT NULL,
        [CodeHash] nvarchar(128) NOT NULL,
        [CodeExpiresAt] datetime2 NOT NULL,
        [FailedAttempts] int NOT NULL,
        [SendCount] int NOT NULL,
        [LastSentAt] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PendingRegistrations] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'IF EXISTS (SELECT 1 FROM AspNetUsers WHERE PhoneNumber IS NOT NULL GROUP BY PhoneNumber HAVING COUNT(*) > 1)
        THROW 50001, ''Migration blocked: duplicate phone numbers exist in AspNetUsers. Resolve them (see Docs/DEPLOYMENT_GUIDE.md section 6) and re-run.'', 1;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'UPDATE AppointmentPayments SET TransactionReference = UPPER(LTRIM(RTRIM(TransactionReference))) WHERE TransactionReference IS NOT NULL;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'IF EXISTS (SELECT 1 FROM AppointmentPayments WHERE TransactionReference IS NOT NULL GROUP BY TransactionReference HAVING COUNT(*) > 1)
        THROW 50002, ''Migration blocked: the same TransactionReference is used by more than one payment. Review these payments (see Docs/DEPLOYMENT_GUIDE.md section 6) and re-run.'', 1;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'DECLARE @id int, @n bigint;
    DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT Id FROM PatientProfiles WHERE PatientNumber IS NULL ORDER BY Id;
    OPEN c; FETCH NEXT FROM c INTO @id;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @n = NEXT VALUE FOR PatientNumberSeq;
        UPDATE PatientProfiles SET PatientNumber = CONCAT(''PT-'', YEAR(CreatedAt), ''-'', RIGHT(CONCAT(''000000'', CAST(@n AS varchar(20))), 6)) WHERE Id = @id;
        FETCH NEXT FROM c INTO @id;
    END
    CLOSE c; DEALLOCATE c;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'UPDATE TriageCases SET Status = 10 WHERE Status = 0 AND AssignedNurseProfileId IS NULL AND AssignedDoctorProfileId IS NULL;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_PatientProfiles_PatientNumber] ON [PatientProfiles] ([PatientNumber]) WHERE [PatientNumber] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_AspNetUsers_PhoneNumber] ON [AspNetUsers] ([PhoneNumber]) WHERE [PhoneNumber] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_AppointmentPayments_TransactionReference] ON [AppointmentPayments] ([TransactionReference]) WHERE [TransactionReference] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PendingRegistrations_NormalizedEmail] ON [PendingRegistrations] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112094227_ClinicHardening', N'10.0.0');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE TABLE [Consultations] (
        [Id] int NOT NULL IDENTITY,
        [AppointmentId] int NOT NULL,
        [PatientProfileId] int NOT NULL,
        [DoctorProfileId] int NOT NULL,
        [ClinicalNotes] nvarchar(4000) NULL,
        [Diagnosis] nvarchar(1000) NULL,
        [TreatmentPlan] nvarchar(2000) NULL,
        [Prescriptions] nvarchar(2000) NULL,
        [FollowUpInstructions] nvarchar(1000) NULL,
        [FollowUpDate] date NULL,
        [IsFinalized] bit NOT NULL,
        [FinalizedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Consultations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Consultations_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Consultations_DoctorProfiles_DoctorProfileId] FOREIGN KEY ([DoctorProfileId]) REFERENCES [DoctorProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Consultations_PatientProfiles_PatientProfileId] FOREIGN KEY ([PatientProfileId]) REFERENCES [PatientProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE TABLE [ConsultationAddenda] (
        [Id] int NOT NULL IDENTITY,
        [ConsultationId] int NOT NULL,
        [Text] nvarchar(2000) NOT NULL,
        [AuthorUserId] nvarchar(450) NOT NULL,
        [AuthorName] nvarchar(200) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ConsultationAddenda] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ConsultationAddenda_Consultations_ConsultationId] FOREIGN KEY ([ConsultationId]) REFERENCES [Consultations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE INDEX [IX_ConsultationAddenda_ConsultationId_CreatedAt] ON [ConsultationAddenda] ([ConsultationId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Consultations_AppointmentId] ON [Consultations] ([AppointmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE INDEX [IX_Consultations_DoctorProfileId_PatientProfileId] ON [Consultations] ([DoctorProfileId], [PatientProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE INDEX [IX_Consultations_PatientProfileId_CreatedAt] ON [Consultations] ([PatientProfileId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207223554_ConsultationRecords', N'10.0.0');
END;

COMMIT;
GO


