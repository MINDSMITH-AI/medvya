# Entity-relationship diagram and application map

> **Generated.** Do not edit by hand. Regenerate with `python3 -I tools/erd/generate.py` after any change to an EF Core model or migration, and commit the result in the same PR. CI runs `python3 -I tools/erd/generate.py --check` and fails when this file is stale (AGENTS.md section 3).

**What is exact and what is inferred**

- *Exact:* every table, column, type, key, nullability, database foreign key and JSON column comes from the EF Core model snapshots (`src/Modules/*/*/Persistence/Migrations/*ModelSnapshot.cs`), and module dependencies from the `.csproj` references.
- *Inferred from column names:* the dotted cross-module links (for example `Appointments.PatientId` to `patients.Patients`). They are **not** database foreign keys: a module never touches another module's tables (AGENTS.md 3.1), so the link is an id the application resolves through a service. The mapping is the `SOFT_REFS` table in `tools/erd/generate.py`.
- *Planned:* the full-feature model in section 5 is read from `docs/03-architecture/data-model.md`; it is a plan, not a schema.

## 1. How the application is linked

One deployable (`Host.Api`) serves the web apps and every module; modules are separate projects that call each other only through application services and contracts; each module owns one SQL schema in one Azure SQL database per country.

```mermaid
flowchart LR
  subgraph Clients
    web["Clinic web app<br/>React 19, served at /app"]
    site["Public site<br/>Razor Pages at /"]
    tv["Waiting-room TV<br/>/queue/tv"]
  end
  subgraph Host["Host.Api (one deployable)"]
    bff["BFF: cookie session,<br/>Entra sign-in with MFA"]
    api["Endpoints, policies,<br/>rate limits, audit filter"]
    hub["SignalR board"]
    jobs["Hangfire jobs<br/>reminders, reviews"]
  end
  web --> bff
  web --> api
  web -.-> hub
  tv --> api
  site --> api
  api --> Tenancy["Tenancy<br/>schema tenancy<br/>21 tables"]
  api --> Identity["Identity<br/>schema identity<br/>5 tables"]
  api --> Patients["Patients<br/>schema patients<br/>7 tables"]
  api --> Scheduling["Scheduling<br/>schema scheduling<br/>15 tables"]
  api --> Encounters["Encounters<br/>schema encounters<br/>32 tables"]
  api --> Prescribing["Prescribing<br/>schema prescribing<br/>18 tables"]
  api --> Notifications["Notifications<br/>schema notifications<br/>5 tables"]
  api --> Audit["Audit<br/>schema audit<br/>1 table"]
  api --> Leads["Leads<br/>schema leads<br/>2 tables"]
  api --> Billing["Billing<br/>schema billing<br/>12 tables"]
  Platform["Platform<br/>schema platform<br/>7 tables (not wired into the host)"]
  jobs --> Notifications
  bff -->|"sign-in"| entra["Microsoft Entra"]
  Notifications -->|"email"| mail["Azure Communication Services Email<br/>or SMTP"]
  Host -->|"secrets, column keys"| kv["Key Vault"]
  Host -->|"telemetry, PHI scrubbed"| ai["Application Insights"]
  Host ==>|"one database, one schema per module"| sql[("Azure SQL<br/>row-level security on TenantId")]
```

## 2. Which module uses which (project references)

An arrow means the project of the first module references the application, domain or API project of the second. Read from the `.csproj` files.

```mermaid
flowchart LR
  Audit -->|"Application"| Identity
  Audit -->|"Application"| Patients
  Audit -->|"Application"| Tenancy
  Billing -->|"Application"| Audit
  Billing -->|"Application"| Encounters
  Billing -->|"Application"| Identity
  Billing -->|"Application"| Patients
  Billing -->|"Application"| Scheduling
  Billing -->|"Application"| Tenancy
  Encounters -->|"Application"| Audit
  Encounters -->|"Application"| Billing
  Encounters -->|"Application"| Identity
  Encounters -->|"Application"| Patients
  Encounters -->|"Application"| Scheduling
  Encounters -->|"Application"| Tenancy
  Identity -->|"Application"| Audit
  Identity -->|"Application"| Notifications
  Identity -->|"Application"| Patients
  Identity -->|"Application"| Tenancy
  Leads -->|"Application"| Audit
  Notifications -->|"Application"| Audit
  Notifications -->|"Application"| Identity
  Notifications -->|"Application"| Patients
  Notifications -->|"Application"| Scheduling
  Notifications -->|"Application"| Tenancy
  Patients -->|"Application"| Audit
  Patients -->|"Application"| Identity
  Patients -->|"Application"| Tenancy
  Platform -->|"Application"| Prescribing
  Platform -->|"Application"| Tenancy
  Prescribing -->|"Application"| Audit
  Prescribing -->|"Application"| Encounters
  Prescribing -->|"Application"| Identity
  Prescribing -->|"Application"| Notifications
  Prescribing -->|"Application"| Patients
  Prescribing -->|"Application"| Tenancy
  Scheduling -->|"Application"| Audit
  Scheduling -->|"Application"| Billing
  Scheduling -->|"Application"| Encounters
  Scheduling -->|"Application"| Identity
  Scheduling -->|"Application"| Patients
  Scheduling -->|"Application"| Prescribing
  Scheduling -->|"Application"| Tenancy
  Tenancy -->|"Application"| Audit
  Tenancy -->|"Application"| Identity
  Tenancy -->|"Application"| Scheduling
```

`Host.Api` references: Audit, Billing, Encounters, Identity, Leads, Notifications, Patients, Prescribing, Scheduling, Tenancy. Modules with no incoming arrow from another module: Leads, Platform.

## 3. How the data links across modules

Dotted lines are ids that point to another module's table without a database foreign key. The label lists up to three columns; `...` means more.

```mermaid
flowchart LR
  audit -.->|"ActorUserId"| identity
  audit -.->|"PatientId"| patients
  audit -.->|"FacilityId"| tenancy
  billing -.->|"ChangedBy, ConfirmedBy, CountedBy, ..."| identity
  billing -.->|"PatientId"| patients
  billing -.->|"AppointmentId"| scheduling
  billing -.->|"DoctorId, FacilityId"| tenancy
  encounters -.->|"ChangedBy, ClosedBy, ConfirmedBy, ..."| identity
  encounters -.->|"MergedFromPatientId, PatientId"| patients
  encounters -.->|"PrescriptionId"| prescribing
  encounters -.->|"AppointmentId"| scheduling
  encounters -.->|"FacilityId"| tenancy
  identity -.->|"MembershipId"| tenancy
  notifications -.->|"ChangedBy, UserId"| identity
  notifications -.->|"PatientId"| patients
  notifications -.->|"AppointmentId"| scheduling
  notifications -.->|"FacilityId"| tenancy
  patients -.->|"ChangedBy, DecidedBy, RegisteredBy"| identity
  patients -.->|"FacilityId"| tenancy
  prescribing -.->|"EncounterId"| encounters
  prescribing -.->|"AddedBy, AuthorisedBy, ChangedBy, ..."| identity
  prescribing -.->|"MergedFromPatientId, PatientId"| patients
  prescribing -.->|"FacilityId"| tenancy
  scheduling -.->|"EncounterId"| encounters
  scheduling -.->|"ActorUserId, BookedBy, ChangedBy, ..."| identity
  scheduling -.->|"MergedFromPatientId, PatientId"| patients
  scheduling -.->|"CalendarId, FacilityId, FromCalendarId, ..."| tenancy
  tenancy -.->|"ActorUserId, ChangedBy, CreatedBy, ..."| identity
  tenancy -.->|"PatientId"| patients
  tenancy -.->|"ChangedByMemberId, SignOffByMemberId"| platform
```

Every tenant-scoped table also carries `TenantId`; it is left out of the picture because it links all modules to `tenancy.Tenants`.

## 4. Tables by module

### Tenancy (schema `tenancy`, 21 tables)

```mermaid
erDiagram
  AccessRequests {
    guid Id PK
    guid DecidedBy "id of identity.Users"
    guid FacilityId FK "FK to Facilities"
    guid PatientId "id of patients.Patients"
    guid RequestedBy "id of identity.Users"
  }
  AccessReviews {
    guid Id PK
  }
  AccessReviewDecisions {
    guid ReviewId PK "id of tenancy.AccessReviews"
    guid MembershipId PK "id of tenancy.Memberships"
    guid DecidedBy "id of identity.Users"
  }
  Closures {
    guid Id PK
    guid FacilityId FK "FK to Facilities"
  }
  CustomRoles {
    guid Id PK
  }
  DoctorLicences {
    guid MembershipId PK, FK "FK to Memberships"
  }
  DoctorProfiles {
    guid MembershipId PK, FK "FK to Memberships"
    guid ChangedBy "id of identity.Users"
  }
  Facilities {
    guid Id PK
  }
  FeatureFlags {
    guid Id PK
    guid ChangedBy "id of identity.Users"
    guid CreatedBy "id of identity.Users"
  }
  FeatureReleases {
    guid Id PK
    guid ChangedByMemberId "id of platform.Members"
    guid SignOffByMemberId "id of platform.Members"
  }
  Invitations {
    guid Id PK
    guid MembershipId FK "FK to Memberships"
  }
  Memberships {
    guid Id PK
    guid CustomRoleId FK "FK to CustomRoles"
    guid FacilityId FK "FK to Facilities"
    guid UserId "id of identity.Users"
  }
  OperatingHours {
    guid Id PK
    guid FacilityId FK "FK to Facilities"
  }
  OrganisationDocuments {
    guid Id PK
  }
  OrganisationRequests {
    guid TenantId PK, FK "FK to Tenants"
  }
  PracticeDefaults {
    guid TenantId PK, FK "FK to Tenants"
  }
  Profiles {
    guid Id PK
    guid ChangedBy "id of identity.Users"
  }
  SettingsChanges {
    guid Id PK
    guid ActorUserId "id of identity.Users"
  }
  Tenants {
    guid Id PK
  }
  TenantIndex {
    guid TenantId PK "id of tenancy.Tenants"
  }
  TermsAcceptances {
    guid Id PK
  }
  identity_Users {
    guid Id PK "other module"
  }
  patients_Patients {
    guid Id PK "other module"
  }
  platform_Members {
    guid Id PK "other module"
  }
  Facilities ||--o{ AccessRequests : "FacilityId"
  identity_Users |o..o{ AccessRequests : "DecidedBy"
  patients_Patients ||..o{ AccessRequests : "PatientId"
  identity_Users ||..o{ AccessRequests : "RequestedBy"
  Tenants ||--o{ AccessReviews : "TenantId"
  AccessReviews ||..o{ AccessReviewDecisions : "ReviewId, no FK"
  Memberships ||..o{ AccessReviewDecisions : "MembershipId, no FK"
  identity_Users |o..o{ AccessReviewDecisions : "DecidedBy"
  Facilities ||--o{ Closures : "FacilityId"
  Tenants ||--o{ CustomRoles : "TenantId"
  Memberships ||--o{ DoctorLicences : "MembershipId"
  Memberships ||--o{ DoctorProfiles : "MembershipId"
  identity_Users |o..o{ DoctorProfiles : "ChangedBy"
  Tenants ||--o{ Facilities : "TenantId"
  Tenants ||--o{ FeatureFlags : "TenantId"
  identity_Users |o..o{ FeatureFlags : "ChangedBy"
  identity_Users |o..o{ FeatureFlags : "CreatedBy"
  platform_Members ||..o{ FeatureReleases : "ChangedByMemberId"
  platform_Members |o..o{ FeatureReleases : "SignOffByMemberId"
  Memberships ||--o{ Invitations : "MembershipId"
  CustomRoles |o--o{ Memberships : "CustomRoleId"
  Facilities ||--o{ Memberships : "FacilityId"
  identity_Users |o..o{ Memberships : "UserId"
  Facilities ||--o{ OperatingHours : "FacilityId"
  Tenants ||--o{ OrganisationDocuments : "TenantId"
  Tenants ||--o{ OrganisationRequests : "TenantId"
  Tenants ||--o{ PracticeDefaults : "TenantId"
  Tenants ||--o{ Profiles : "TenantId"
  identity_Users |o..o{ Profiles : "ChangedBy"
  Tenants ||--o{ SettingsChanges : "TenantId"
  identity_Users |o..o{ SettingsChanges : "ActorUserId"
  Tenants ||--o{ TermsAcceptances : "TenantId"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `AccessRequests` | 11 | Id | tenant-scoped |
| `AccessReviews` | 5 | Id | tenant-scoped |
| `AccessReviewDecisions` | 6 | ReviewId, MembershipId | tenant-scoped |
| `Closures` | 5 | Id | tenant-scoped |
| `CustomRoles` | 6 | Id | tenant-scoped |
| `DoctorLicences` | 10 | MembershipId | tenant-scoped |
| `DoctorProfiles` | 12 | MembershipId | tenant-scoped |
| `Facilities` | 12 | Id | tenant-scoped |
| `FeatureFlags` | 10 | Id | tenant-scoped |
| `FeatureReleases` | 11 | Id |  |
| `Invitations` | 11 | Id | tenant-scoped |
| `Memberships` | 8 | Id | tenant-scoped |
| `OperatingHours` | 6 | Id | tenant-scoped |
| `OrganisationDocuments` | 8 | Id | tenant-scoped |
| `OrganisationRequests` | 6 | TenantId | tenant-scoped |
| `PracticeDefaults` | 13 | TenantId | tenant-scoped |
| `Profiles` | 13 | Id | tenant-scoped |
| `SettingsChanges` | 8 | Id | tenant-scoped |
| `Tenants` | 10 | Id |  |
| `TenantIndex` | 1 | TenantId | tenant-scoped |
| `TermsAcceptances` | 5 | Id | append-only ledger; tenant-scoped |

<details><summary><code>tenancy.AccessRequests</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `DecidedAt` | timestamptz | yes |  |
| `DecidedBy` | guid | yes | id of `identity.Users` |
| `ExpiresAt` | timestamptz | yes |  |
| `FacilityId` | guid |  | FK to `Facility` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Reason` | character varying(30) |  |  |
| `RequestedAt` | timestamptz |  |  |
| `RequestedBy` | guid |  | id of `identity.Users` |
| `Status` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>tenancy.AccessReviews</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CompletedAt` | timestamptz | yes |  |
| `Quarter` | character varying(8) |  |  |
| `StartedAt` | timestamptz |  |  |
| `TenantId` | guid |  | FK to `Tenant` |

</details>

<details><summary><code>tenancy.AccessReviewDecisions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `ReviewId` | guid |  |  |
| `MembershipId` | guid |  |  |
| `DecidedAt` | timestamptz |  |  |
| `DecidedBy` | guid | yes | id of `identity.Users` |
| `Decision` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>tenancy.Closures</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Date` | date |  |  |
| `FacilityId` | guid |  | FK to `Facility` |
| `Name` | character varying(100) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>tenancy.CustomRoles</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BaseRole` | character varying(40) |  |  |
| `Capabilities` | character varying(400) |  |  |
| `CreatedAt` | timestamptz |  |  |
| `Name` | character varying(60) |  |  |
| `TenantId` | guid |  | FK to `Tenant` |

</details>

<details><summary><code>tenancy.DoctorLicences</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `MembershipId` | guid |  | FK to `Membership` |
| `AttestedAt` | timestamptz |  |  |
| `AttestedBy` | guid | yes |  |
| `Authority` | character varying(20) |  |  |
| `Category` | character varying(40) |  |  |
| `CertificateName` | character varying(200) |  |  |
| `ExpiresOn` | date | yes |  |
| `Number` | character varying(20) |  |  |
| `SubmittedAt` | timestamptz |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>tenancy.DoctorProfiles</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `MembershipId` | guid |  | FK to `Membership` |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `FollowUpFeeMinor` | bigint |  |  |
| `FullName` | character varying(200) |  |  |
| `Languages` | character varying(200) |  |  |
| `NewVisitFeeMinor` | bigint |  |  |
| `Qualifications` | character varying(200) |  |  |
| `Room` | character varying(50) |  |  |
| `SignatureKey` | character varying(200) |  |  |
| `Specialty` | character varying(100) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>tenancy.Facilities</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Address` | character varying(500) |  |  |
| `CertificateKey` | character varying(200) |  |  |
| `CertificateName` | character varying(200) |  |  |
| `Name` | character varying(200) |  |  |
| `NurseRoom` | character varying(50) |  |  |
| `TaxNumber` | character varying(20) |  |  |
| `TenantId` | guid |  | FK to `Tenant` |
| `TimeZone` | character varying(64) |  |  |
| `WifiDaily` | bool |  |  |
| `WifiNetwork` | character varying(32) |  |  |
| `WifiPassword` | character varying(63) |  |  |

</details>

<details><summary><code>tenancy.FeatureFlags</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `Description` | character varying(500) |  |  |
| `Enabled` | bool |  |  |
| `Key` | character varying(100) |  |  |
| `Owner` | character varying(100) |  |  |
| `TenantId` | guid |  | FK to `Tenant` |

</details>

<details><summary><code>tenancy.FeatureReleases</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedByMemberId` | guid |  | id of `platform.Members` |
| `ClinicalSignOff` | character varying(500) |  |  |
| `Country` | character(2) |  |  |
| `Key` | character varying(100) |  |  |
| `Organisations` | uuid[] |  |  |
| `Percentage` | int |  |  |
| `SignOffAt` | timestamptz | yes |  |
| `SignOffByMemberId` | guid | yes | id of `platform.Members` |
| `Stage` | character varying(20) |  |  |

</details>

<details><summary><code>tenancy.Invitations</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AcceptedAt` | timestamptz | yes |  |
| `AlsoFacilityIds` | uuid[] |  |  |
| `CreatedAt` | timestamptz |  |  |
| `Email` | character varying(254) |  |  |
| `ExpiresAt` | timestamptz |  |  |
| `InvitedBy` | guid |  |  |
| `MembershipId` | guid |  | FK to `Membership` |
| `RevokedAt` | timestamptz | yes |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `TokenHash` | bytes |  |  |

</details>

<details><summary><code>tenancy.Memberships</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CustomRoleId` | guid | yes | FK to `CustomRole` |
| `FacilityId` | guid |  | FK to `Facility` |
| `IsOwner` | bool |  |  |
| `Role` | character varying(40) |  |  |
| `Status` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UserId` | guid | yes | id of `identity.Users` |

</details>

<details><summary><code>tenancy.OperatingHours</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Closes` | time |  |  |
| `FacilityId` | guid |  | FK to `Facility` |
| `Opens` | time |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Weekday` | int |  |  |

</details>

<details><summary><code>tenancy.OrganisationDocuments</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BlobKey` | character varying(120) |  |  |
| `ContentType` | character varying(40) |  |  |
| `Kind` | character varying(40) |  |  |
| `SizeBytes` | bigint |  |  |
| `TenantId` | guid |  | FK to `Tenant` |
| `UploadedAt` | timestamptz |  |  |
| `UploadedBy` | guid |  |  |

</details>

<details><summary><code>tenancy.OrganisationRequests</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | FK to `Tenant` |
| `ItContactEmail` | character varying(254) |  |  |
| `ItContactName` | character varying(200) |  |  |
| `LastReason` | character varying(500) |  |  |
| `SubmittedAt` | timestamptz | yes |  |
| `Type` | character varying(20) |  |  |

</details>

<details><summary><code>tenancy.PracticeDefaults</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | FK to `Tenant` |
| `Currency` | character(3) |  |  |
| `FollowUpFeeMinor` | bigint |  |  |
| `Languages` | character varying(200) |  |  |
| `NewVisitFeeMinor` | bigint |  |  |
| `NoteTemplates` | text |  |  |
| `PatientStart` | character varying(10) |  |  |
| `Qualifications` | character varying(200) |  |  |
| `SaturdayHours` | text |  |  |
| `SlotMinutes` | int |  |  |
| `Specialty` | character varying(100) |  |  |
| `WeekdayHours` | text |  |  |
| `xmin` | xid |  |  |

</details>

<details><summary><code>tenancy.Profiles</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Address` | character varying(500) |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `Email` | character varying(254) |  |  |
| `LogoKey` | character varying(200) |  |  |
| `Phone` | character varying(30) |  |  |
| `RegistrationExpiresOn` | date | yes |  |
| `RegistrationNumber` | character varying(50) |  |  |
| `SignatureLine` | bool |  |  |
| `TaxNumber` | character varying(30) |  |  |
| `TenantId` | guid |  | FK to `Tenant` |
| `xmin` | xid |  |  |

</details>

<details><summary><code>tenancy.SettingsChanges</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ActorUserId` | guid | yes | id of `identity.Users` |
| `After` | text |  |  |
| `Before` | text |  |  |
| `OccurredAt` | timestamptz |  |  |
| `ResourceId` | guid | yes |  |
| `Section` | character varying(40) |  |  |
| `TenantId` | guid |  | FK to `Tenant` |

</details>

<details><summary><code>tenancy.Tenants</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BookedFirst` | bool |  |  |
| `ClinicalAccess` | character varying(30) |  |  |
| `CountryCode` | character(2) |  |  |
| `CreatedAt` | timestamptz |  |  |
| `IdleTimeoutMinutes` | int |  |  |
| `Name` | character varying(200) |  |  |
| `QueueOrder` | character varying(20) |  |  |
| `ResidencyRegion` | character varying(40) |  |  |
| `State` | character varying(20) |  |  |

</details>

<details><summary><code>tenancy.TenantIndex</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>tenancy.TermsAcceptances</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AcceptedAt` | timestamptz |  |  |
| `AcceptedBy` | guid |  |  |
| `TenantId` | guid |  | FK to `Tenant` |
| `TermsVersion` | character varying(32) |  |  |

</details>

### Identity (schema `identity`, 5 tables)

```mermaid
erDiagram
  OnboardingDrafts {
    guid UserId PK, FK "FK to Users"
  }
  PatientSessions {
    guid Id PK
  }
  SmsSignIns {
    bytes PhoneHash PK
  }
  Sessions {
    guid Id PK
    guid MembershipId "id of tenancy.Memberships"
    guid UserId FK "FK to Users"
  }
  Users {
    guid Id PK
  }
  tenancy_Memberships {
    guid Id PK "other module"
  }
  Users ||--o{ OnboardingDrafts : "UserId"
  Users ||--o{ Sessions : "UserId"
  tenancy_Memberships |o..o{ Sessions : "MembershipId"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `OnboardingDrafts` | 6 | UserId |  |
| `PatientSessions` | 8 | Id |  |
| `SmsSignIns` | 8 | PhoneHash |  |
| `Sessions` | 12 | Id | tenant-scoped |
| `Users` | 4 | Id |  |

<details><summary><code>identity.OnboardingDrafts</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `UserId` | guid |  | FK to `StaffUser` |
| `CompletedAt` | timestamptz | yes |  |
| `Country` | character(2) |  |  |
| `Data` | text |  |  |
| `Step` | int |  |  |
| `UpdatedAt` | timestamptz |  |  |

</details>

<details><summary><code>identity.PatientSessions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `Device` | character varying(64) |  |  |
| `LastSeenAt` | timestamptz |  |  |
| `PhoneHash` | bytes |  |  |
| `PreviousRefreshTokenHash` | bytes |  |  |
| `RefreshTokenHash` | bytes |  |  |
| `RevokedAt` | timestamptz | yes |  |

</details>

<details><summary><code>identity.SmsSignIns</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `PhoneHash` | bytes |  |  |
| `CodeExpiresAt` | timestamptz | yes |  |
| `CodeHash` | bytes |  |  |
| `CodesSent` | int |  |  |
| `LastSentAt` | timestamptz | yes |  |
| `LockedUntil` | timestamptz | yes |  |
| `WindowStartedAt` | timestamptz |  |  |
| `WrongCodes` | int |  |  |

</details>

<details><summary><code>identity.Sessions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `Device` | character varying(64) |  |  |
| `IdleTimeoutMinutes` | int |  |  |
| `LastSeenAt` | timestamptz |  |  |
| `MembershipId` | guid | yes | id of `tenancy.Memberships` |
| `PreviousRefreshTokenHash` | bytes |  |  |
| `PushToken` | character varying(512) |  |  |
| `RefreshTokenHash` | bytes |  |  |
| `RevokedAt` | timestamptz | yes |  |
| `TenantId` | guid | yes | `tenancy.Tenants` |
| `UserId` | guid |  | FK to `StaffUser` |

</details>

<details><summary><code>identity.Users</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `DisplayName` | character varying(200) |  |  |
| `Issuer` | character varying(256) |  |  |
| `Subject` | character varying(256) |  |  |

</details>

### Patients (schema `patients`, 7 tables)

```mermaid
erDiagram
  ConsentReceipts {
    guid Id PK
    guid DecidedBy "id of identity.Users"
    guid PatientId FK "FK to Patients"
  }
  MergeRequests {
    guid Id PK
    guid CandidatePatientId FK "FK to Patients"
    guid DecidedBy "id of identity.Users"
    guid PatientId FK "FK to Patients"
  }
  Patients {
    guid Id PK
    guid ChangedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedIntoPatientId "id of patients.Patients"
    guid RegisteredBy "id of identity.Users"
  }
  Identifiers {
    guid Id PK
    guid MovedFromPatientId "id of patients.Patients"
    guid PatientId FK "FK to Patients"
  }
  Relationships {
    guid Id PK
    guid PatientId FK "FK to Patients"
  }
  PayerCoverages {
    guid Id PK
    guid PatientId FK "FK to Patients"
  }
  DataKeys {
    guid TenantId PK "id of tenancy.Tenants"
    charactervarying Purpose PK
  }
  identity_Users {
    guid Id PK "other module"
  }
  tenancy_Facilities {
    guid Id PK "other module"
  }
  Patients ||--o{ ConsentReceipts : "PatientId"
  identity_Users |o..o{ ConsentReceipts : "DecidedBy"
  Patients ||--o{ MergeRequests : "CandidatePatientId"
  Patients ||--o{ MergeRequests : "PatientId"
  identity_Users |o..o{ MergeRequests : "DecidedBy"
  identity_Users |o..o{ Patients : "ChangedBy"
  tenancy_Facilities ||..o{ Patients : "FacilityId"
  Patients |o..o{ Patients : "MergedIntoPatientId, no FK"
  identity_Users |o..o{ Patients : "RegisteredBy"
  Patients ||--o{ Identifiers : "PatientId"
  Patients |o..o{ Identifiers : "MovedFromPatientId, no FK"
  Patients ||--o{ Relationships : "PatientId"
  Patients ||--o{ PayerCoverages : "PatientId"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `ConsentReceipts` | 10 | Id | append-only ledger; tenant-scoped |
| `MergeRequests` | 12 | Id | tenant-scoped |
| `Patients` | 26 | Id | tenant-scoped |
| `Identifiers` | 9 | Id | tenant-scoped |
| `Relationships` | 8 | Id | tenant-scoped |
| `PayerCoverages` | 9 | Id | tenant-scoped |
| `DataKeys` | 4 | TenantId, Purpose | tenant-scoped |

<details><summary><code>patients.ConsentReceipts</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Channel` | character varying(12) |  |  |
| `DecidedAt` | timestamptz |  |  |
| `DecidedBy` | guid | yes | id of `identity.Users` |
| `Granted` | bool |  |  |
| `Jurisdiction` | character varying(8) |  |  |
| `PatientId` | guid |  | FK to `Patient` |
| `PolicyVersion` | character varying(32) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Type` | character varying(24) |  |  |

</details>

<details><summary><code>patients.MergeRequests</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CandidatePatientId` | guid |  | FK to `Patient` |
| `DecidedAt` | timestamptz |  |  |
| `DecidedBy` | guid | yes | id of `identity.Users` |
| `FirstApprovedBy` | guid | yes |  |
| `MergedAt` | timestamptz | yes |  |
| `PatientId` | guid |  | FK to `Patient` |
| `SecondApprovedBy` | guid | yes |  |
| `Status` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UnmergedAt` | timestamptz | yes |  |
| `UnmergedBy` | guid | yes |  |

</details>

<details><summary><code>patients.Patients</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AlternatePhone` | character varying(20) |  |  |
| `ArabicName` | character varying(200) |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `CountryCode` | character(2) |  |  |
| `DateOfBirth` | date |  |  |
| `DateOfBirthEstimated` | bool |  |  |
| `Email` | character varying(254) |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `FullName` | character varying(200) |  |  |
| `GenderIdentity` | character varying(50) |  |  |
| `IdempotencyKeyHash` | character(64) |  |  |
| `IdempotencyRequestHash` | character(64) |  |  |
| `MergedIntoPatientId` | guid | yes | id of `patients.Patients` |
| `Mobile` | character varying(20) |  |  |
| `Mrn` | character varying(32) |  |  |
| `Nationality` | character(2) |  |  |
| `PreferredLanguage` | character varying(35) |  |  |
| `RegisteredAt` | timestamptz |  |  |
| `RegisteredBy` | guid | yes | id of `identity.Users` |
| `SearchKey` | text |  |  |
| `SexAtBirth` | character varying(20) |  |  |
| `Status` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `xmin` | xid |  |  |

</details>

<details><summary><code>patients.Identifiers</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `DisplayCipher` | bytes |  |  |
| `ExpiresOn` | date | yes |  |
| `LookupCipher` | bytes |  |  |
| `LookupIndex` | bytes |  |  |
| `MovedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | FK to `Patient` |
| `Scheme` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>patients.Relationships</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `IsEmergencyContact` | bool |  |  |
| `IsGuardian` | bool |  |  |
| `Name` | character varying(200) |  |  |
| `PatientId` | guid |  | FK to `Patient` |
| `Phone` | character varying(20) |  |  |
| `Relationship` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>patients.PayerCoverages</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Kind` | character varying(20) |  |  |
| `MemberNumberCipher` | bytes |  |  |
| `Network` | character varying(100) |  |  |
| `PatientId` | guid |  | FK to `Patient` |
| `PayerName` | character varying(200) |  |  |
| `Plan` | character varying(100) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `ValidTo` | date | yes |  |

</details>

<details><summary><code>patients.DataKeys</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Purpose` | character varying(20) |  |  |
| `WrapKeyId` | character varying(300) |  |  |
| `Wrapped` | bytes |  |  |

</details>

### Scheduling (schema `scheduling`, 15 tables)

```mermaid
erDiagram
  Appointments {
    guid Id PK
    guid BookedBy "id of identity.Users"
    guid CalendarId "doctor or room"
    guid ChangedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  AppointmentReschedules {
    guid Id PK
    guid ActorUserId "id of identity.Users"
    guid AppointmentId FK "FK to Appointments"
    guid FromCalendarId "doctor or room"
    guid ToCalendarId "doctor or room"
  }
  BookingConflicts {
    guid Id PK
    guid CalendarId "doctor or room"
    guid FacilityId "id of tenancy.Facilities"
  }
  MetricBaselines {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
    guid RecordedBy "id of identity.Users"
  }
  OutboxEvents {
    guid Id PK
  }
  OutboxTenants {
    guid TenantId PK "id of tenancy.Tenants"
  }
  QueueDisplays {
    guid Id PK
    guid CreatedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
  }
  QueueTokens {
    guid Id PK
    guid AppointmentId FK "FK to Appointments"
    guid CalendarId "doctor or room"
    guid FacilityId "id of tenancy.Facilities"
  }
  ScheduleExceptions {
    guid Id PK
    guid CalendarId "doctor or room"
    guid CreatedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
  }
  Resources {
    guid Id PK
    guid CreatedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
  }
  ScheduleSlots {
    guid Id PK
    guid AppointmentId FK "FK to Appointments"
    guid CalendarId "doctor or room"
    guid FacilityId "id of tenancy.Facilities"
  }
  Templates {
    guid Id PK
    guid CalendarId "doctor or room"
    guid ChangedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
  }
  SlotHolds {
    guid Id PK
    guid CalendarId "doctor or room"
    guid FacilityId "id of tenancy.Facilities"
    guid HeldBy "id of identity.Users"
  }
  VisitStatusEvents {
    guid Id PK
    guid ActorUserId "id of identity.Users"
    guid AppointmentId FK "FK to Appointments"
  }
  Waitlist {
    guid Id PK
    guid AppointmentId "id of scheduling.Appointments"
    guid CalendarId "doctor or room"
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid PatientId "id of patients.Patients"
    guid RequestedBy "id of identity.Users"
  }
  encounters_Encounters {
    guid Id PK "other module"
  }
  identity_Users {
    guid Id PK "other module"
  }
  patients_Patients {
    guid Id PK "other module"
  }
  tenancy_Facilities {
    guid Id PK "other module"
  }
  tenancy_Memberships {
    guid Id PK "other module"
  }
  identity_Users |o..o{ Appointments : "BookedBy"
  tenancy_Memberships ||..o{ Appointments : "CalendarId (doctor calendar)"
  Resources ||..o{ Appointments : "CalendarId (room calendar)"
  identity_Users |o..o{ Appointments : "ChangedBy"
  tenancy_Facilities ||..o{ Appointments : "FacilityId"
  patients_Patients |o..o{ Appointments : "MergedFromPatientId"
  patients_Patients ||..o{ Appointments : "PatientId"
  Appointments ||--o{ AppointmentReschedules : "AppointmentId"
  identity_Users |o..o{ AppointmentReschedules : "ActorUserId"
  tenancy_Memberships ||..o{ AppointmentReschedules : "FromCalendarId (doctor calendar)"
  Resources ||..o{ AppointmentReschedules : "FromCalendarId (room calendar)"
  tenancy_Memberships ||..o{ AppointmentReschedules : "ToCalendarId (doctor calendar)"
  Resources ||..o{ AppointmentReschedules : "ToCalendarId (room calendar)"
  tenancy_Memberships ||..o{ BookingConflicts : "CalendarId (doctor calendar)"
  Resources ||..o{ BookingConflicts : "CalendarId (room calendar)"
  tenancy_Facilities ||..o{ BookingConflicts : "FacilityId"
  tenancy_Facilities ||..o{ MetricBaselines : "FacilityId"
  identity_Users |o..o{ MetricBaselines : "RecordedBy"
  identity_Users |o..o{ QueueDisplays : "CreatedBy"
  tenancy_Facilities ||..o{ QueueDisplays : "FacilityId"
  Appointments ||--o{ QueueTokens : "AppointmentId"
  tenancy_Memberships ||..o{ QueueTokens : "CalendarId (doctor calendar)"
  Resources ||..o{ QueueTokens : "CalendarId (room calendar)"
  tenancy_Facilities ||..o{ QueueTokens : "FacilityId"
  tenancy_Memberships ||..o{ ScheduleExceptions : "CalendarId (doctor calendar)"
  Resources ||..o{ ScheduleExceptions : "CalendarId (room calendar)"
  identity_Users |o..o{ ScheduleExceptions : "CreatedBy"
  tenancy_Facilities ||..o{ ScheduleExceptions : "FacilityId"
  identity_Users |o..o{ Resources : "CreatedBy"
  tenancy_Facilities ||..o{ Resources : "FacilityId"
  Appointments ||--o{ ScheduleSlots : "AppointmentId"
  tenancy_Memberships ||..o{ ScheduleSlots : "CalendarId (doctor calendar)"
  Resources ||..o{ ScheduleSlots : "CalendarId (room calendar)"
  tenancy_Facilities ||..o{ ScheduleSlots : "FacilityId"
  tenancy_Memberships ||..o{ Templates : "CalendarId (doctor calendar)"
  Resources ||..o{ Templates : "CalendarId (room calendar)"
  identity_Users |o..o{ Templates : "ChangedBy"
  tenancy_Facilities ||..o{ Templates : "FacilityId"
  tenancy_Memberships ||..o{ SlotHolds : "CalendarId (doctor calendar)"
  Resources ||..o{ SlotHolds : "CalendarId (room calendar)"
  tenancy_Facilities ||..o{ SlotHolds : "FacilityId"
  identity_Users ||..o{ SlotHolds : "HeldBy"
  Appointments ||--o{ VisitStatusEvents : "AppointmentId"
  identity_Users |o..o{ VisitStatusEvents : "ActorUserId"
  Appointments |o..o{ Waitlist : "AppointmentId, no FK"
  tenancy_Memberships |o..o{ Waitlist : "CalendarId (doctor calendar)"
  Resources |o..o{ Waitlist : "CalendarId (room calendar)"
  encounters_Encounters |o..o{ Waitlist : "EncounterId"
  tenancy_Facilities ||..o{ Waitlist : "FacilityId"
  patients_Patients ||..o{ Waitlist : "PatientId"
  identity_Users |o..o{ Waitlist : "RequestedBy"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `Appointments` | 25 | Id | tenant-scoped |
| `AppointmentReschedules` | 12 | Id | tenant-scoped |
| `BookingConflicts` | 5 | Id | tenant-scoped |
| `MetricBaselines` | 10 | Id | tenant-scoped |
| `OutboxEvents` | 7 | Id | tenant-scoped |
| `OutboxTenants` | 1 | TenantId | tenant-scoped |
| `QueueDisplays` | 9 | Id | tenant-scoped |
| `QueueTokens` | 9 | Id | tenant-scoped |
| `ScheduleExceptions` | 12 | Id | tenant-scoped |
| `Resources` | 6 | Id | tenant-scoped |
| `ScheduleSlots` | 6 | Id | tenant-scoped |
| `Templates` | 8 | Id | tenant-scoped |
| `SlotHolds` | 10 | Id | tenant-scoped |
| `VisitStatusEvents` | 10 | Id | tenant-scoped |
| `Waitlist` | 21 | Id | tenant-scoped |

<details><summary><code>scheduling.Appointments</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BookedAt` | timestamptz |  |  |
| `BookedBy` | guid | yes | id of `identity.Users` |
| `CalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `CalendarKind` | character varying(20) |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `Channel` | character varying(20) |  |  |
| `End` | timestamptz |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `IdempotencyKeyHash` | character(64) |  |  |
| `IdempotencyRequestHash` | character(64) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `ReasonCategory` | character varying(30) |  |  |
| `ReasonText` | character varying(500) |  |  |
| `ResourceId` | guid | yes |  |
| `Room` | character varying(50) |  |  |
| `SeriesId` | guid | yes |  |
| `Start` | timestamptz |  |  |
| `State` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Unscheduled` | bool |  |  |
| `VisitType` | character varying(30) |  |  |
| `WalkIn` | bool |  |  |

</details>

<details><summary><code>scheduling.AppointmentReschedules</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ActorUserId` | guid | yes | id of `identity.Users` |
| `AppointmentId` | guid |  | FK to `Appointment` |
| `FromCalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `FromEnd` | timestamptz |  |  |
| `FromStart` | timestamptz |  |  |
| `OccurredAt` | timestamptz |  |  |
| `ReassignReason` | character varying(30) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `ToCalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `ToEnd` | timestamptz |  |  |
| `ToStart` | timestamptz |  |  |

</details>

<details><summary><code>scheduling.BookingConflicts</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `OccurredAt` | timestamptz |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>scheduling.MetricBaselines</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `FromDate` | date |  |  |
| `Method` | character varying(200) |  |  |
| `Metric` | character varying(30) |  |  |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid | yes | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `ToDate` | date |  |  |
| `Value` | int |  |  |

</details>

<details><summary><code>scheduling.OutboxEvents</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AggregateId` | guid |  |  |
| `OccurredAt` | timestamptz |  |  |
| `Payload` | text |  |  |
| `PublishedAt` | timestamptz | yes |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Type` | character varying(100) |  |  |

</details>

<details><summary><code>scheduling.OutboxTenants</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>scheduling.QueueDisplays</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Name` | character varying(60) |  |  |
| `RevokedAt` | timestamptz | yes |  |
| `RevokedBy` | guid | yes |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `TokenHash` | bytes |  |  |

</details>

<details><summary><code>scheduling.QueueTokens</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid |  | FK to `Appointment` |
| `CalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `Date` | date |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `IssuedAt` | timestamptz |  |  |
| `Number` | int |  |  |
| `Prefix` | character varying(4) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>scheduling.ScheduleExceptions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `End` | time | yes |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `FromDate` | date |  |  |
| `Kind` | character varying(20) |  |  |
| `Reason` | character varying(60) |  |  |
| `Start` | time | yes |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `ToDate` | date |  |  |

</details>

<details><summary><code>scheduling.Resources</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Name` | character varying(100) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>scheduling.ScheduleSlots</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid |  | FK to `Appointment` |
| `CalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `SlotStart` | timestamptz |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>scheduling.Templates</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `CalendarKind` | character varying(20) |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `SlotMinutes` | int |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>scheduling.SlotHolds</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CalendarId` | guid |  | doctor or room (`CalendarKind`) |
| `End` | timestamptz |  |  |
| `ExpiresAt` | timestamptz |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `HeldBy` | guid |  | id of `identity.Users` |
| `ResourceId` | guid | yes |  |
| `Start` | timestamptz |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `VisitType` | character varying(30) |  |  |

</details>

<details><summary><code>scheduling.VisitStatusEvents</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ActorUserId` | guid | yes | id of `identity.Users` |
| `AppointmentId` | guid |  | FK to `Appointment` |
| `CancelReason` | character varying(30) |  |  |
| `CheckInMs` | int | yes |  |
| `FromState` | character varying(20) |  |  |
| `Note` | character varying(500) |  |  |
| `OccurredAt` | timestamptz |  |  |
| `State` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>scheduling.Waitlist</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid | yes | id of `scheduling.Appointments` |
| `CalendarId` | guid | yes | doctor or room (`CalendarKind`) |
| `ChangedAt` | timestamptz |  |  |
| `Days` | int |  |  |
| `DueOn` | date | yes |  |
| `EncounterId` | guid | yes | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `FollowUp` | character varying(10) |  |  |
| `From` | time | yes |  |
| `OfferCalendarId` | guid | yes |  |
| `OfferExpiresAt` | timestamptz | yes |  |
| `OfferStart` | timestamptz | yes |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `ReasonCategory` | character varying(30) |  |  |
| `RequestedAt` | timestamptz |  |  |
| `RequestedBy` | guid | yes | id of `identity.Users` |
| `State` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Until` | time | yes |  |
| `VisitType` | character varying(30) |  |  |

</details>

### Encounters (schema `encounters`, 32 tables)

```mermaid
erDiagram
  Allergies {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
    guid StatusSetBy "id of identity.Users"
  }
  CareChecks {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  CareGoals {
    guid Id PK
    guid CreatedBy "id of identity.Users"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  CareTargets {
    guid Id PK
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid SetBy "id of identity.Users"
  }
  ClinicNoteTemplates {
    guid TenantId PK "id of tenancy.Tenants"
  }
  ClinicalDocuments {
    guid Id PK
    guid ChangedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid PatientId "id of patients.Patients"
  }
  ConsultNotes {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
  }
  DentalConsents {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  DentalEstimateAcceptances {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  DentalFindings {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  DentalHistoryChecks {
    guid Id PK
    guid ConfirmedBy "id of identity.Users"
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  DentalPlanItems {
    guid Id PK
    guid ChangedBy "id of identity.Users"
    guid CreatedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  DentalStagesDone {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  DoctorNoteTemplates {
    guid Id PK
    guid UserId "id of identity.Users"
  }
  Encounters {
    guid Id PK
    guid AppointmentId "id of scheduling.Appointments"
    guid EndedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid LeadClinicianId "id of identity.Users"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  EncounterHandovers {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
    guid FromClinicianId "id of identity.Users"
    guid ToClinicianId "id of identity.Users"
  }
  GeriatricAssessments {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  HistoryEntries {
    guid Id PK
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  Immunisations {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  Intakes {
    guid Id PK
    guid AppointmentId "id of scheduling.Appointments"
    guid FacilityId "id of tenancy.Facilities"
    guid HandedOffBy "id of identity.Users"
    guid MergedFromPatientId "id of patients.Patients"
    guid NoKnownAllergiesBy "id of identity.Users"
    guid PatientId "id of patients.Patients"
  }
  IntakeEscalations {
    guid Id PK
    guid AppointmentId "id of scheduling.Appointments"
    guid EscalatedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  MedicationDecisions {
    guid Id PK
    guid DecidedBy "id of identity.Users"
    guid EncounterId "id of encounters.Encounters"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  MedicationReconciliations {
    guid Id PK
    guid ConfirmedBy "id of identity.Users"
    guid EncounterId "id of encounters.Encounters"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  MedicationStatements {
    guid Id PK
    guid AppointmentId "id of scheduling.Appointments"
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid PrescriptionId "id of prescribing.AuthorisedPrescriptions"
    guid RecordedBy "id of identity.Users"
  }
  MilestoneResponses {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  Observations {
    guid Id PK
    guid AppointmentId "id of scheduling.Appointments"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
    guid VerifiedBy "id of identity.Users"
  }
  OutboxEvents {
    guid Id PK
  }
  PregnancyEpisodes {
    guid Id PK
    guid ClosedBy "id of identity.Users"
    guid DangerSignsCounselledBy "id of identity.Users"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid StartedBy "id of identity.Users"
  }
  PregnancyRuledOuts {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  Problems {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid RecordedBy "id of identity.Users"
  }
  SignedNotePdfs {
    guid Id PK
    guid NoteId "id of encounters.ConsultNotes"
    guid RenderedBy "id of identity.Users"
  }
  SignedNoteVersions {
    guid Id PK
    guid AmendsVersionId "id of encounters.SignedNoteVersions"
    guid EncounterId "id of encounters.Encounters"
    guid NoteId "id of encounters.ConsultNotes"
    guid SignedBy "id of identity.Users"
  }
  identity_Users {
    guid Id PK "other module"
  }
  patients_Patients {
    guid Id PK "other module"
  }
  prescribing_AuthorisedPrescriptions {
    guid Id PK "other module"
  }
  scheduling_Appointments {
    guid Id PK "other module"
  }
  tenancy_Facilities {
    guid Id PK "other module"
  }
  tenancy_Facilities |o..o{ Allergies : "FacilityId"
  patients_Patients |o..o{ Allergies : "MergedFromPatientId"
  patients_Patients ||..o{ Allergies : "PatientId"
  identity_Users |o..o{ Allergies : "RecordedBy"
  identity_Users |o..o{ Allergies : "StatusSetBy"
  tenancy_Facilities ||..o{ CareChecks : "FacilityId"
  patients_Patients |o..o{ CareChecks : "MergedFromPatientId"
  patients_Patients ||..o{ CareChecks : "PatientId"
  identity_Users ||..o{ CareChecks : "RecordedBy"
  identity_Users ||..o{ CareGoals : "CreatedBy"
  patients_Patients |o..o{ CareGoals : "MergedFromPatientId"
  patients_Patients ||..o{ CareGoals : "PatientId"
  patients_Patients |o..o{ CareTargets : "MergedFromPatientId"
  patients_Patients ||..o{ CareTargets : "PatientId"
  identity_Users ||..o{ CareTargets : "SetBy"
  identity_Users |o..o{ ClinicalDocuments : "ChangedBy"
  tenancy_Facilities ||..o{ ClinicalDocuments : "FacilityId"
  patients_Patients ||..o{ ClinicalDocuments : "PatientId"
  Encounters ||..o{ ConsultNotes : "EncounterId, no FK"
  Encounters ||..o{ DentalConsents : "EncounterId, no FK"
  tenancy_Facilities ||..o{ DentalConsents : "FacilityId"
  patients_Patients |o..o{ DentalConsents : "MergedFromPatientId"
  patients_Patients ||..o{ DentalConsents : "PatientId"
  identity_Users ||..o{ DentalConsents : "RecordedBy"
  tenancy_Facilities ||..o{ DentalEstimateAcceptances : "FacilityId"
  patients_Patients |o..o{ DentalEstimateAcceptances : "MergedFromPatientId"
  patients_Patients ||..o{ DentalEstimateAcceptances : "PatientId"
  identity_Users ||..o{ DentalEstimateAcceptances : "RecordedBy"
  Encounters ||..o{ DentalFindings : "EncounterId, no FK"
  tenancy_Facilities ||..o{ DentalFindings : "FacilityId"
  patients_Patients |o..o{ DentalFindings : "MergedFromPatientId"
  patients_Patients ||..o{ DentalFindings : "PatientId"
  identity_Users ||..o{ DentalFindings : "RecordedBy"
  identity_Users ||..o{ DentalHistoryChecks : "ConfirmedBy"
  Encounters ||..o{ DentalHistoryChecks : "EncounterId, no FK"
  tenancy_Facilities ||..o{ DentalHistoryChecks : "FacilityId"
  patients_Patients |o..o{ DentalHistoryChecks : "MergedFromPatientId"
  patients_Patients ||..o{ DentalHistoryChecks : "PatientId"
  identity_Users ||..o{ DentalPlanItems : "ChangedBy"
  identity_Users ||..o{ DentalPlanItems : "CreatedBy"
  tenancy_Facilities ||..o{ DentalPlanItems : "FacilityId"
  patients_Patients |o..o{ DentalPlanItems : "MergedFromPatientId"
  patients_Patients ||..o{ DentalPlanItems : "PatientId"
  Encounters ||..o{ DentalStagesDone : "EncounterId, no FK"
  tenancy_Facilities ||..o{ DentalStagesDone : "FacilityId"
  patients_Patients |o..o{ DentalStagesDone : "MergedFromPatientId"
  patients_Patients ||..o{ DentalStagesDone : "PatientId"
  identity_Users ||..o{ DoctorNoteTemplates : "UserId"
  scheduling_Appointments ||..o{ Encounters : "AppointmentId"
  identity_Users |o..o{ Encounters : "EndedBy"
  tenancy_Facilities ||..o{ Encounters : "FacilityId"
  identity_Users ||..o{ Encounters : "LeadClinicianId"
  patients_Patients |o..o{ Encounters : "MergedFromPatientId"
  patients_Patients ||..o{ Encounters : "PatientId"
  Encounters ||..o{ EncounterHandovers : "EncounterId, no FK"
  identity_Users ||..o{ EncounterHandovers : "FromClinicianId"
  identity_Users ||..o{ EncounterHandovers : "ToClinicianId"
  tenancy_Facilities ||..o{ GeriatricAssessments : "FacilityId"
  patients_Patients |o..o{ GeriatricAssessments : "MergedFromPatientId"
  patients_Patients ||..o{ GeriatricAssessments : "PatientId"
  identity_Users ||..o{ GeriatricAssessments : "RecordedBy"
  patients_Patients |o..o{ HistoryEntries : "MergedFromPatientId"
  patients_Patients ||..o{ HistoryEntries : "PatientId"
  identity_Users ||..o{ HistoryEntries : "RecordedBy"
  tenancy_Facilities ||..o{ Immunisations : "FacilityId"
  patients_Patients |o..o{ Immunisations : "MergedFromPatientId"
  patients_Patients ||..o{ Immunisations : "PatientId"
  identity_Users ||..o{ Immunisations : "RecordedBy"
  scheduling_Appointments ||..o{ Intakes : "AppointmentId"
  tenancy_Facilities ||..o{ Intakes : "FacilityId"
  identity_Users |o..o{ Intakes : "HandedOffBy"
  patients_Patients |o..o{ Intakes : "MergedFromPatientId"
  identity_Users |o..o{ Intakes : "NoKnownAllergiesBy"
  patients_Patients ||..o{ Intakes : "PatientId"
  scheduling_Appointments ||..o{ IntakeEscalations : "AppointmentId"
  identity_Users ||..o{ IntakeEscalations : "EscalatedBy"
  tenancy_Facilities ||..o{ IntakeEscalations : "FacilityId"
  patients_Patients |o..o{ IntakeEscalations : "MergedFromPatientId"
  patients_Patients ||..o{ IntakeEscalations : "PatientId"
  identity_Users ||..o{ MedicationDecisions : "DecidedBy"
  Encounters ||..o{ MedicationDecisions : "EncounterId, no FK"
  patients_Patients |o..o{ MedicationDecisions : "MergedFromPatientId"
  patients_Patients ||..o{ MedicationDecisions : "PatientId"
  identity_Users ||..o{ MedicationReconciliations : "ConfirmedBy"
  Encounters ||..o{ MedicationReconciliations : "EncounterId, no FK"
  patients_Patients |o..o{ MedicationReconciliations : "MergedFromPatientId"
  patients_Patients ||..o{ MedicationReconciliations : "PatientId"
  scheduling_Appointments |o..o{ MedicationStatements : "AppointmentId"
  Encounters |o..o{ MedicationStatements : "EncounterId, no FK"
  tenancy_Facilities |o..o{ MedicationStatements : "FacilityId"
  patients_Patients |o..o{ MedicationStatements : "MergedFromPatientId"
  patients_Patients ||..o{ MedicationStatements : "PatientId"
  prescribing_AuthorisedPrescriptions |o..o{ MedicationStatements : "PrescriptionId"
  identity_Users |o..o{ MedicationStatements : "RecordedBy"
  tenancy_Facilities ||..o{ MilestoneResponses : "FacilityId"
  patients_Patients |o..o{ MilestoneResponses : "MergedFromPatientId"
  patients_Patients ||..o{ MilestoneResponses : "PatientId"
  identity_Users ||..o{ MilestoneResponses : "RecordedBy"
  scheduling_Appointments |o..o{ Observations : "AppointmentId"
  tenancy_Facilities |o..o{ Observations : "FacilityId"
  patients_Patients |o..o{ Observations : "MergedFromPatientId"
  patients_Patients ||..o{ Observations : "PatientId"
  identity_Users |o..o{ Observations : "RecordedBy"
  identity_Users |o..o{ Observations : "VerifiedBy"
  identity_Users |o..o{ PregnancyEpisodes : "ClosedBy"
  identity_Users |o..o{ PregnancyEpisodes : "DangerSignsCounselledBy"
  patients_Patients |o..o{ PregnancyEpisodes : "MergedFromPatientId"
  patients_Patients ||..o{ PregnancyEpisodes : "PatientId"
  identity_Users ||..o{ PregnancyEpisodes : "StartedBy"
  tenancy_Facilities ||..o{ PregnancyRuledOuts : "FacilityId"
  patients_Patients |o..o{ PregnancyRuledOuts : "MergedFromPatientId"
  patients_Patients ||..o{ PregnancyRuledOuts : "PatientId"
  identity_Users ||..o{ PregnancyRuledOuts : "RecordedBy"
  Encounters |o..o{ Problems : "EncounterId, no FK"
  patients_Patients |o..o{ Problems : "MergedFromPatientId"
  patients_Patients ||..o{ Problems : "PatientId"
  identity_Users |o..o{ Problems : "RecordedBy"
  ConsultNotes ||..o{ SignedNotePdfs : "NoteId, no FK"
  identity_Users ||..o{ SignedNotePdfs : "RenderedBy"
  SignedNoteVersions |o..o{ SignedNoteVersions : "AmendsVersionId, no FK"
  Encounters ||..o{ SignedNoteVersions : "EncounterId, no FK"
  ConsultNotes ||..o{ SignedNoteVersions : "NoteId, no FK"
  identity_Users ||..o{ SignedNoteVersions : "SignedBy"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `Allergies` | 14 | Id | tenant-scoped |
| `CareChecks` | 9 | Id | tenant-scoped |
| `CareGoals` | 11 | Id | tenant-scoped |
| `CareTargets` | 8 | Id | tenant-scoped |
| `ClinicNoteTemplates` | 2 | TenantId | tenant-scoped |
| `ClinicalDocuments` | 16 | Id | tenant-scoped |
| `ConsultNotes` | 16 | Id | tenant-scoped |
| `DentalConsents` | 18 | Id | tenant-scoped |
| `DentalEstimateAcceptances` | 12 | Id | tenant-scoped |
| `DentalFindings` | 12 | Id | tenant-scoped |
| `DentalHistoryChecks` | 10 | Id | tenant-scoped |
| `DentalPlanItems` | 23 | Id | tenant-scoped |
| `DentalStagesDone` | 11 | Id | tenant-scoped |
| `DoctorNoteTemplates` | 4 | Id | tenant-scoped |
| `Encounters` | 14 | Id | tenant-scoped |
| `EncounterHandovers` | 7 | Id | tenant-scoped |
| `GeriatricAssessments` | 19 | Id | tenant-scoped |
| `HistoryEntries` | 8 | Id | tenant-scoped |
| `Immunisations` | 14 | Id | tenant-scoped |
| `Intakes` | 14 | Id | tenant-scoped |
| `IntakeEscalations` | 9 | Id | tenant-scoped |
| `MedicationDecisions` | 15 | Id | tenant-scoped |
| `MedicationReconciliations` | 7 | Id | tenant-scoped |
| `MedicationStatements` | 19 | Id | tenant-scoped |
| `MilestoneResponses` | 11 | Id | tenant-scoped |
| `Observations` | 17 | Id | tenant-scoped |
| `OutboxEvents` | 7 | Id | tenant-scoped |
| `PregnancyEpisodes` | 22 | Id | tenant-scoped |
| `PregnancyRuledOuts` | 7 | Id | tenant-scoped |
| `Problems` | 17 | Id | tenant-scoped |
| `SignedNotePdfs` | 8 | Id | append-only ledger; tenant-scoped |
| `SignedNoteVersions` | 18 | Id | append-only ledger; tenant-scoped |

<details><summary><code>encounters.Allergies</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `FacilityId` | guid | yes | id of `tenancy.Facilities` |
| `Kind` | character varying(20) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Reaction` | character varying(200) |  |  |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid | yes | id of `identity.Users` |
| `Source` | character varying(20) |  |  |
| `Status` | character varying(20) |  |  |
| `StatusSetAt` | timestamptz | yes |  |
| `StatusSetBy` | guid | yes | id of `identity.Users` |
| `Substance` | character varying(200) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.CareChecks</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `DoneOn` | date |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Kind` | character varying(30) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.CareGoals</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid |  | id of `identity.Users` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `ProgressPercent` | int |  |  |
| `Target` | character varying(200) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Text` | character varying(200) |  |  |
| `UpdatedAt` | timestamptz |  |  |
| `UpdatedBy` | guid |  |  |

</details>

<details><summary><code>encounters.CareTargets</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Code` | character varying(30) |  |  |
| `LimitHundredths` | int |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `SetAt` | timestamptz |  |  |
| `SetBy` | guid |  | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.ClinicNoteTemplates</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | `tenancy.Tenants` |
| `TemplateKeys` | text[] |  |  |

</details>

<details><summary><code>encounters.ClinicalDocuments</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BlobKey` | character varying(64) |  |  |
| `ChangedAt` | timestamptz | yes |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `ContentType` | character varying(50) |  |  |
| `DocumentDate` | date |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `ScanStatus` | character varying(20) |  |  |
| `Sha256` | character varying(64) |  |  |
| `SizeBytes` | bigint |  |  |
| `Source` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Type` | character varying(20) |  |  |
| `UploadedAt` | timestamptz |  |  |
| `UploadedBy` | guid |  |  |

</details>

<details><summary><code>encounters.ConsultNotes</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ChiefComplaintAt` | timestamptz | yes |  |
| `ChiefComplaintBy` | guid | yes |  |
| `ChiefComplaintSource` | character varying(20) |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `Manual` | bool |  |  |
| `RecordingConsent` | character varying(20) |  |  |
| `Sections` | jsonb |  |  |
| `Status` | character varying(20) |  |  |
| `TemplateKey` | character varying(50) |  |  |
| `TemplateVersion` | int |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UndecidedAi` | text[] |  |  |
| `UpdatedAt` | timestamptz |  |  |
| `UpdatedBy` | guid |  |  |
| `Version` | int |  |  |

</details>

<details><summary><code>encounters.DentalConsents</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BlobKey` | character varying(200) |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Language` | character varying(5) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `PlanItemId` | guid |  |  |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `Sha256` | character(64) |  |  |
| `SignedAt` | timestamptz |  |  |
| `SignedByName` | character varying(200) |  |  |
| `TemplateKey` | character varying(30) |  |  |
| `TemplateVersion` | int |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `WithdrawalReason` | character varying(200) |  |  |
| `WithdrawnAt` | timestamptz | yes |  |
| `WithdrawnBy` | guid | yes |  |

</details>

<details><summary><code>encounters.DentalEstimateAcceptances</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AcceptedAt` | timestamptz |  |  |
| `AcceptedByName` | character varying(120) |  |  |
| `Currency` | character varying(3) |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `ItemsKey` | character varying(64) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Method` | character varying(20) |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `TotalMinor` | bigint |  |  |

</details>

<details><summary><code>encounters.DentalFindings</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Condition` | character varying(20) |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Note` | character varying(200) |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `Surfaces` | character varying(5) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Tooth` | character varying(2) |  |  |

</details>

<details><summary><code>encounters.DentalHistoryChecks</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ConfirmedAt` | timestamptz |  |  |
| `ConfirmedBy` | guid |  | id of `identity.Users` |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Note` | character varying(500) |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Yes` | text[] |  |  |

</details>

<details><summary><code>encounters.DentalPlanItems</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid |  | id of `identity.Users` |
| `ConsentKey` | character varying(30) |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid |  | id of `identity.Users` |
| `Currency` | character varying(3) |  |  |
| `DoneAppointmentId` | guid | yes |  |
| `DoneAt` | timestamptz | yes |  |
| `EstimateMinor` | bigint |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Phase` | int |  |  |
| `Reason` | character varying(200) |  |  |
| `ServiceId` | guid |  |  |
| `ServiceName` | character varying(200) |  |  |
| `StagesKey` | character varying(30) |  |  |
| `Status` | character varying(20) |  |  |
| `Surfaces` | character varying(5) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Tooth` | character varying(2) |  |  |
| `Version` | xid |  |  |

</details>

<details><summary><code>encounters.DentalStagesDone</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `DoneAt` | timestamptz |  |  |
| `DoneBy` | guid |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `PlanItemId` | guid |  |  |
| `Stage` | int |  |  |
| `StageName` | character varying(40) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.DoctorNoteTemplates</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `TemplateKeys` | text[] |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UserId` | guid |  | id of `identity.Users` |

</details>

<details><summary><code>encounters.Encounters</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid |  | id of `scheduling.Appointments` |
| `AuthorityMode` | character varying(20) |  |  |
| `EndedAt` | timestamptz | yes |  |
| `EndedBy` | guid | yes | id of `identity.Users` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `IdentityConfirmedAt` | timestamptz | yes |  |
| `IdentityConfirmedBy` | guid | yes |  |
| `LeadClinicianId` | guid |  | id of `identity.Users` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `StartedAt` | timestamptz |  |  |
| `Status` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.EncounterHandovers</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `At` | timestamptz |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FromClinicianId` | guid |  | id of `identity.Users` |
| `Reason` | character varying(500) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `ToClinicianId` | guid |  | id of `identity.Users` |

</details>

<details><summary><code>encounters.GeriatricAssessments</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Adl` | int | yes |  |
| `AssessedAt` | timestamptz |  |  |
| `ClinicalFrailtyScale` | int | yes |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `FallsLast12Months` | int | yes |  |
| `Iadl` | int | yes |  |
| `LyingDiastolic` | int | yes |  |
| `LyingSystolic` | int | yes |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `MiniCog` | int | yes |  |
| `NutritionNote` | character varying(500) |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Phq2` | int | yes |  |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `StandingDiastolic` | int | yes |  |
| `StandingSystolic` | int | yes |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `TimedUpAndGoTenths` | int | yes |  |

</details>

<details><summary><code>encounters.HistoryEntries</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `Section` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Text` | character varying(2000) |  |  |

</details>

<details><summary><code>encounters.Immunisations</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Batch` | character varying(50) |  |  |
| `DeferReason` | character varying(500) |  |  |
| `Dose` | int |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `GivenBy` | character varying(100) |  |  |
| `GivenOn` | date | yes |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Outcome` | character varying(20) |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Vaccine` | character varying(20) |  |  |

</details>

<details><summary><code>encounters.Intakes</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid |  | id of `scheduling.Appointments` |
| `ChiefComplaint` | character varying(500) |  |  |
| `ChiefComplaintAt` | timestamptz | yes |  |
| `ChiefComplaintBy` | guid | yes |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `HandedOffAt` | timestamptz | yes |  |
| `HandedOffBy` | guid | yes | id of `identity.Users` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `NoKnownAllergiesAt` | timestamptz | yes |  |
| `NoKnownAllergiesBy` | guid | yes | id of `identity.Users` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UpdatedAt` | timestamptz |  |  |

</details>

<details><summary><code>encounters.IntakeEscalations</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid |  | id of `scheduling.Appointments` |
| `EscalatedAt` | timestamptz |  |  |
| `EscalatedBy` | guid |  | id of `identity.Users` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Reason` | character varying(500) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.MedicationDecisions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `DecidedAt` | timestamptz |  |  |
| `DecidedBy` | guid |  | id of `identity.Users` |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `EndsOn` | date | yes |  |
| `FromDose` | character varying(100) |  |  |
| `Kind` | character varying(20) |  |  |
| `MedicineKey` | character varying(200) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Name` | character varying(200) |  |  |
| `NewDose` | character varying(100) |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Reason` | character varying(500) |  |  |
| `Steps` | jsonb |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.MedicationReconciliations</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ConfirmedAt` | timestamptz |  |  |
| `ConfirmedBy` | guid |  | id of `identity.Users` |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.MedicationStatements</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid | yes | id of `scheduling.Appointments` |
| `Dose` | character varying(200) |  |  |
| `EncounterId` | guid | yes | id of `encounters.Encounters` |
| `FacilityId` | guid | yes | id of `tenancy.Facilities` |
| `Frequency` | character varying(50) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Name` | character varying(200) |  |  |
| `NeedsClarification` | bool |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `PrescriptionId` | guid | yes | id of `prescribing.AuthorisedPrescriptions` |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid | yes | id of `identity.Users` |
| `ReviewedAt` | timestamptz | yes |  |
| `ReviewedBy` | guid | yes |  |
| `Source` | character varying(20) |  |  |
| `State` | character varying(20) |  |  |
| `StoppedAt` | timestamptz | yes |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.MilestoneResponses</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Answer` | character varying(20) |  |  |
| `AnsweredBy` | character varying(20) |  |  |
| `Band` | character varying(20) |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Milestone` | character varying(50) |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.Observations</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid | yes | id of `scheduling.Appointments` |
| `Code` | character varying(30) |  |  |
| `CorrectionReason` | character varying(500) |  |  |
| `FacilityId` | guid | yes | id of `tenancy.Facilities` |
| `Flag` | character varying(20) |  |  |
| `FlagKept` | bool |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `PreviousAt` | timestamptz | yes |  |
| `PreviousTenths` | int | yes |  |
| `RecordedBy` | guid | yes | id of `identity.Users` |
| `Source` | character varying(20) |  |  |
| `TakenAt` | timestamptz |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `ValueHundredths` | int |  |  |
| `VerifiedBy` | guid | yes | id of `identity.Users` |

</details>

<details><summary><code>encounters.OutboxEvents</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AggregateId` | guid |  |  |
| `OccurredAt` | timestamptz |  |  |
| `Payload` | text |  |  |
| `PublishedAt` | timestamptz | yes |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Type` | character varying(100) |  |  |

</details>

<details><summary><code>encounters.PregnancyEpisodes</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Abortions` | int | yes |  |
| `ClosedAt` | timestamptz | yes |  |
| `ClosedBy` | guid | yes | id of `identity.Users` |
| `DangerSignsCounselledAt` | timestamptz | yes |  |
| `DangerSignsCounselledBy` | guid | yes | id of `identity.Users` |
| `DatedBy` | character varying(10) |  |  |
| `DatingReason` | character varying(20) |  |  |
| `DueDate` | date |  |  |
| `Gravida` | int | yes |  |
| `Living` | int | yes |  |
| `Lmp` | date | yes |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Outcome` | character varying(20) |  |  |
| `Para` | int | yes |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `PreviousDueDate` | date | yes |  |
| `ScanDate` | date | yes |  |
| `ScanGestationDays` | int | yes |  |
| `StartedAt` | timestamptz |  |  |
| `StartedBy` | guid |  | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.PregnancyRuledOuts</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid |  | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>encounters.Problems</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CodeSystem` | character varying(20) |  |  |
| `CodeSystemVersion` | character varying(30) |  |  |
| `Description` | character varying(200) |  |  |
| `EncounterId` | guid | yes | id of `encounters.Encounters` |
| `Icd10Code` | character varying(10) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `OnsetOn` | date | yes |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid | yes | id of `identity.Users` |
| `Source` | character varying(20) |  |  |
| `Status` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UpdatedAt` | timestamptz | yes |  |
| `UpdatedBy` | guid | yes |  |
| `Verification` | character varying(20) |  |  |

</details>

<details><summary><code>encounters.SignedNotePdfs</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Content` | bytes |  |  |
| `NoteId` | guid |  | id of `encounters.ConsultNotes` |
| `RenderedAt` | timestamptz |  |  |
| `RenderedBy` | guid |  | id of `identity.Users` |
| `Sha256` | character varying(64) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `VersionNo` | int |  |  |

</details>

<details><summary><code>encounters.SignedNoteVersions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AmendsVersionId` | guid | yes | id of `encounters.SignedNoteVersions` |
| `AtSigning` | jsonb |  |  |
| `ChiefComplaintAt` | timestamptz | yes |  |
| `ChiefComplaintBy` | guid | yes |  |
| `ChiefComplaintSource` | character varying(20) |  |  |
| `ContentHash` | character varying(64) |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `Manual` | bool |  |  |
| `NoteId` | guid |  | id of `encounters.ConsultNotes` |
| `Reason` | character varying(500) |  |  |
| `Sections` | jsonb |  |  |
| `SignedAt` | timestamptz |  |  |
| `SignedBy` | guid |  | id of `identity.Users` |
| `TemplateKey` | character varying(50) |  |  |
| `TemplateVersion` | int |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `VersionNo` | int |  |  |

</details>

### Prescribing (schema `prescribing`, 18 tables)

```mermaid
erDiagram
  AuthorisedPrescriptions {
    guid Id PK
    guid AuthorisedBy "id of identity.Users"
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
  }
  Orders {
    guid Id PK
    guid CreatedBy "id of identity.Users"
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid OrderedBy "id of identity.Users"
    guid PatientId "id of patients.Patients"
  }
  FormularyBrands {
    guid Id PK
    guid AddedBy "id of identity.Users"
    guid FormularyItemId FK "FK to FormularyItems"
  }
  FormularyItems {
    guid Id PK
    guid AddedBy "id of identity.Users"
  }
  OrderSets {
    guid Id PK
    guid CreatedBy "id of identity.Users"
  }
  PharmacyDispatchEvents {
    guid Id PK
    guid ChangedBy "id of identity.Users"
    guid ShareId "id of prescribing.RxShares"
  }
  PrescriptionCancellations {
    guid Id PK
    guid PrescriptionId "id of prescribing.AuthorisedPrescriptions"
  }
  PrescriptionDiscards {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
  }
  PrescriptionItems {
    guid Id PK
    guid CreatedBy "id of identity.Users"
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid FormularyItemId "id of prescribing.FormularyItems"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  PrescriptionPdfs {
    guid Id PK
    guid PrescriptionId "id of prescribing.AuthorisedPrescriptions"
    guid RenderedBy "id of identity.Users"
  }
  PrintedPapers {
    guid Id PK
    guid DoctorId "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid RenderedBy "id of identity.Users"
  }
  Referrals {
    guid Id PK
    guid CreatedBy "id of identity.Users"
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
    guid SentBy "id of identity.Users"
  }
  ReferralEvents {
    guid Id PK
  }
  RxAdvice {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
  }
  RxAlertOverrides {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid MergedFromPatientId "id of patients.Patients"
    guid PatientId "id of patients.Patients"
  }
  RxLayoutApprovals {
    guid Id PK
    guid UserId "id of identity.Users"
  }
  RxShares {
    guid Id PK
    guid EncounterId "id of encounters.Encounters"
    guid FacilityId "id of tenancy.Facilities"
    guid PdfId "id of prescribing.PrescriptionPdfs"
    guid PrescriptionId "id of prescribing.AuthorisedPrescriptions"
    guid SharedBy "id of identity.Users"
  }
  RxShareCodes {
    guid Id PK
    guid ShareId "id of prescribing.RxShares"
  }
  encounters_Encounters {
    guid Id PK "other module"
  }
  identity_Users {
    guid Id PK "other module"
  }
  patients_Patients {
    guid Id PK "other module"
  }
  tenancy_Facilities {
    guid Id PK "other module"
  }
  identity_Users ||..o{ AuthorisedPrescriptions : "AuthorisedBy"
  encounters_Encounters ||..o{ AuthorisedPrescriptions : "EncounterId"
  tenancy_Facilities ||..o{ AuthorisedPrescriptions : "FacilityId"
  identity_Users ||..o{ Orders : "CreatedBy"
  encounters_Encounters ||..o{ Orders : "EncounterId"
  tenancy_Facilities ||..o{ Orders : "FacilityId"
  patients_Patients |o..o{ Orders : "MergedFromPatientId"
  identity_Users |o..o{ Orders : "OrderedBy"
  patients_Patients ||..o{ Orders : "PatientId"
  FormularyItems ||--o{ FormularyBrands : "FormularyItemId"
  identity_Users |o..o{ FormularyBrands : "AddedBy"
  identity_Users |o..o{ FormularyItems : "AddedBy"
  identity_Users ||..o{ OrderSets : "CreatedBy"
  identity_Users ||..o{ PharmacyDispatchEvents : "ChangedBy"
  RxShares ||..o{ PharmacyDispatchEvents : "ShareId, no FK"
  AuthorisedPrescriptions ||..o{ PrescriptionCancellations : "PrescriptionId, no FK"
  encounters_Encounters ||..o{ PrescriptionDiscards : "EncounterId"
  identity_Users ||..o{ PrescriptionItems : "CreatedBy"
  encounters_Encounters ||..o{ PrescriptionItems : "EncounterId"
  tenancy_Facilities ||..o{ PrescriptionItems : "FacilityId"
  FormularyItems |o..o{ PrescriptionItems : "FormularyItemId, no FK"
  patients_Patients |o..o{ PrescriptionItems : "MergedFromPatientId"
  patients_Patients ||..o{ PrescriptionItems : "PatientId"
  AuthorisedPrescriptions ||..o{ PrescriptionPdfs : "PrescriptionId, no FK"
  identity_Users ||..o{ PrescriptionPdfs : "RenderedBy"
  identity_Users ||..o{ PrintedPapers : "DoctorId"
  tenancy_Facilities ||..o{ PrintedPapers : "FacilityId"
  identity_Users ||..o{ PrintedPapers : "RenderedBy"
  identity_Users ||..o{ Referrals : "CreatedBy"
  encounters_Encounters |o..o{ Referrals : "EncounterId"
  tenancy_Facilities ||..o{ Referrals : "FacilityId"
  patients_Patients |o..o{ Referrals : "MergedFromPatientId"
  patients_Patients ||..o{ Referrals : "PatientId"
  identity_Users |o..o{ Referrals : "SentBy"
  encounters_Encounters ||..o{ RxAdvice : "EncounterId"
  encounters_Encounters ||..o{ RxAlertOverrides : "EncounterId"
  tenancy_Facilities ||..o{ RxAlertOverrides : "FacilityId"
  patients_Patients |o..o{ RxAlertOverrides : "MergedFromPatientId"
  patients_Patients ||..o{ RxAlertOverrides : "PatientId"
  identity_Users ||..o{ RxLayoutApprovals : "UserId"
  encounters_Encounters ||..o{ RxShares : "EncounterId"
  tenancy_Facilities ||..o{ RxShares : "FacilityId"
  PrescriptionPdfs ||..o{ RxShares : "PdfId, no FK"
  AuthorisedPrescriptions ||..o{ RxShares : "PrescriptionId, no FK"
  identity_Users ||..o{ RxShares : "SharedBy"
  RxShares ||..o{ RxShareCodes : "ShareId, no FK"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `AuthorisedPrescriptions` | 12 | Id | append-only ledger; tenant-scoped |
| `Orders` | 15 | Id | tenant-scoped |
| `FormularyBrands` | 6 | Id | tenant-scoped |
| `FormularyItems` | 17 | Id | tenant-scoped |
| `OrderSets` | 6 | Id | tenant-scoped |
| `PharmacyDispatchEvents` | 8 | Id | append-only ledger; tenant-scoped |
| `PrescriptionCancellations` | 6 | Id | tenant-scoped |
| `PrescriptionDiscards` | 6 | Id | tenant-scoped |
| `PrescriptionItems` | 22 | Id | tenant-scoped |
| `PrescriptionPdfs` | 9 | Id | append-only ledger; tenant-scoped |
| `PrintedPapers` | 13 | Id | append-only ledger; tenant-scoped |
| `Referrals` | 19 | Id | tenant-scoped |
| `ReferralEvents` | 8 | Id | tenant-scoped |
| `RxAdvice` | 6 | Id | tenant-scoped |
| `RxAlertOverrides` | 12 | Id | tenant-scoped |
| `RxLayoutApprovals` | 5 | Id | append-only ledger; tenant-scoped |
| `RxShares` | 14 | Id | append-only ledger; tenant-scoped |
| `RxShareCodes` | 8 | Id | tenant-scoped |

<details><summary><code>prescribing.AuthorisedPrescriptions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Advice` | text |  |  |
| `AuthorisedAt` | timestamptz |  |  |
| `AuthorisedBy` | guid |  | id of `identity.Users` |
| `ContentHash` | character varying(64) |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Lines` | jsonb |  |  |
| `RuleSetVersion` | character varying(40) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `VerifyCode` | character varying(22) |  |  |
| `VersionNo` | int |  |  |

</details>

<details><summary><code>prescribing.Orders</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid |  | id of `identity.Users` |
| `Destination` | character varying(100) |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Kind` | character varying(20) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `Name` | character varying(200) |  |  |
| `Note` | character varying(200) |  |  |
| `OrderedAt` | timestamptz | yes |  |
| `OrderedBy` | guid | yes | id of `identity.Users` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `State` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.FormularyBrands</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AddedAt` | timestamptz |  |  |
| `AddedBy` | guid | yes | id of `identity.Users` |
| `FormularyItemId` | guid |  | FK to `FormularyItem` |
| `Name` | character varying(100) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.FormularyItems</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Active` | bool |  |  |
| `AddedAt` | timestamptz | yes |  |
| `AddedBy` | guid | yes | id of `identity.Users` |
| `Atc` | character varying(7) |  |  |
| `Brands` | text[] |  |  |
| `Country` | character varying(2) |  |  |
| `DefaultSig` | character varying(200) |  |  |
| `Form` | character varying(40) |  |  |
| `Generic` | character varying(200) |  |  |
| `NationalCode` | character varying(30) |  |  |
| `RegClass` | character varying(20) |  |  |
| `RegisterCode` | character varying(40) |  |  |
| `RegisterRelease` | character varying(40) |  |  |
| `Source` | character varying(20) |  |  |
| `Strength` | character varying(50) |  |  |
| `TenantId` | guid | yes | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.OrderSets</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid |  | id of `identity.Users` |
| `Items` | text[] |  |  |
| `Name` | character varying(100) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.PharmacyDispatchEvents</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid |  | id of `identity.Users` |
| `DispensedAt` | timestamptz | yes |  |
| `PharmacyRef` | character varying(50) |  |  |
| `ShareId` | guid |  | id of `prescribing.RxShares` |
| `State` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.PrescriptionCancellations</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CancelledAt` | timestamptz |  |  |
| `CancelledBy` | guid |  |  |
| `PrescriptionId` | guid |  | id of `prescribing.AuthorisedPrescriptions` |
| `Reason` | character varying(200) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.PrescriptionDiscards</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `DiscardedAt` | timestamptz |  |  |
| `DiscardedBy` | guid |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `Reason` | character varying(200) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.PrescriptionItems</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid |  | id of `identity.Users` |
| `Dose` | character varying(9) |  |  |
| `DoseUnit` | character varying(20) |  |  |
| `DurationDays` | int | yes |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Form` | character varying(40) |  |  |
| `FormularyItemId` | guid | yes | id of `prescribing.FormularyItems` |
| `Frequency` | character varying(20) |  |  |
| `Included` | bool |  |  |
| `Instructions` | character varying(200) |  |  |
| `Medicine` | character varying(200) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Quantity` | int | yes |  |
| `Route` | character varying(20) |  |  |
| `Strength` | character varying(50) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Timing` | character varying(20) |  |  |
| `UpdatedAt` | timestamptz |  |  |

</details>

<details><summary><code>prescribing.PrescriptionPdfs</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BlobKey` | character varying(200) |  |  |
| `Content` | bytes |  |  |
| `Paper` | character varying(2) |  |  |
| `PrescriptionId` | guid |  | id of `prescribing.AuthorisedPrescriptions` |
| `RenderedAt` | timestamptz |  |  |
| `RenderedBy` | guid |  | id of `identity.Users` |
| `Sha256` | character varying(64) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.PrintedPapers</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BlobKey` | character varying(200) |  |  |
| `ContentHash` | character varying(64) |  |  |
| `DoctorId` | guid |  | id of `identity.Users` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Items` | int |  |  |
| `Kind` | character varying(20) |  |  |
| `RenderedAt` | timestamptz |  |  |
| `RenderedBy` | guid |  | id of `identity.Users` |
| `Sha256` | character varying(64) |  |  |
| `SourceId` | guid |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `VerifyCode` | character varying(22) |  |  |

</details>

<details><summary><code>prescribing.Referrals</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Channel` | character varying(20) |  |  |
| `ConsentDecidedAt` | timestamptz | yes |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid |  | id of `identity.Users` |
| `Direction` | character varying(10) |  |  |
| `EncounterId` | guid | yes | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `LetterDocumentId` | guid | yes |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Provider` | character varying(200) |  |  |
| `Reason` | character varying(500) |  |  |
| `Sections` | character varying(60) |  |  |
| `SentAt` | timestamptz | yes |  |
| `SentBy` | guid | yes | id of `identity.Users` |
| `State` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Urgency` | character varying(10) |  |  |

</details>

<details><summary><code>prescribing.ReferralEvents</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `At` | timestamptz |  |  |
| `By` | guid |  |  |
| `DocumentId` | guid | yes |  |
| `Note` | character varying(200) |  |  |
| `ReferralId` | guid |  |  |
| `State` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.RxAdvice</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Text` | character varying(1000) |  |  |
| `UpdatedAt` | timestamptz |  |  |
| `UpdatedBy` | guid |  |  |

</details>

<details><summary><code>prescribing.RxAlertOverrides</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AlertKey` | character varying(200) |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Kind` | character varying(30) |  |  |
| `MergedFromPatientId` | guid | yes | id of `patients.Patients` |
| `OverriddenAt` | timestamptz |  |  |
| `OverriddenBy` | guid |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `Reason` | character varying(200) |  |  |
| `RuleSetVersion` | character varying(40) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.RxLayoutApprovals</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ApprovedAt` | timestamptz |  |  |
| `LayoutVersion` | int |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UserId` | guid |  | id of `identity.Users` |

</details>

<details><summary><code>prescribing.RxShares</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Channel` | character varying(10) |  |  |
| `EncounterId` | guid |  | id of `encounters.Encounters` |
| `ExpiresAt` | timestamptz |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `LinkHash` | bytes |  |  |
| `PdfId` | guid |  | id of `prescribing.PrescriptionPdfs` |
| `PharmacyEmail` | character varying(254) |  |  |
| `PharmacyName` | character varying(100) |  |  |
| `PrescriptionId` | guid |  | id of `prescribing.AuthorisedPrescriptions` |
| `Recipient` | character varying(10) |  |  |
| `SharedAt` | timestamptz |  |  |
| `SharedBy` | guid |  | id of `identity.Users` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>prescribing.RxShareCodes</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Attempts` | int |  |  |
| `CodeHash` | bytes |  |  |
| `ExpiresAt` | timestamptz |  |  |
| `SentAt` | timestamptz |  |  |
| `ShareId` | guid |  | id of `prescribing.RxShares` |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UsedAt` | timestamptz | yes |  |

</details>

### Notifications (schema `notifications`, 5 tables)

```mermaid
erDiagram
  Notifications {
    guid Id PK
    guid AppointmentId "id of scheduling.Appointments"
    guid FacilityId "id of tenancy.Facilities"
    guid PatientId "id of patients.Patients"
  }
  Attempts {
    guid Id PK
    guid NotificationId "id of notifications.Notifications"
  }
  Preferences {
    guid TenantId PK "id of tenancy.Tenants"
    guid ChangedBy "id of identity.Users"
  }
  StaffNotifications {
    guid Id PK
    guid FacilityId "id of tenancy.Facilities"
  }
  StaffNotificationReads {
    guid NotificationId PK "id of notifications.Notifications"
    guid UserId PK "id of identity.Users"
  }
  identity_Users {
    guid Id PK "other module"
  }
  patients_Patients {
    guid Id PK "other module"
  }
  scheduling_Appointments {
    guid Id PK "other module"
  }
  tenancy_Facilities {
    guid Id PK "other module"
  }
  scheduling_Appointments ||..o{ Notifications : "AppointmentId"
  tenancy_Facilities ||..o{ Notifications : "FacilityId"
  patients_Patients ||..o{ Notifications : "PatientId"
  Notifications ||..o{ Attempts : "NotificationId, no FK"
  identity_Users |o..o{ Preferences : "ChangedBy"
  tenancy_Facilities ||..o{ StaffNotifications : "FacilityId"
  Notifications ||..o{ StaffNotificationReads : "NotificationId, no FK"
  identity_Users ||..o{ StaffNotificationReads : "UserId"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `Notifications` | 17 | Id | tenant-scoped |
| `Attempts` | 6 | Id | tenant-scoped |
| `Preferences` | 12 | TenantId | tenant-scoped |
| `StaffNotifications` | 10 | Id | tenant-scoped |
| `StaffNotificationReads` | 4 | NotificationId, UserId | tenant-scoped |

<details><summary><code>notifications.Notifications</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid |  | id of `scheduling.Appointments` |
| `AppointmentStart` | timestamptz |  |  |
| `Attempts` | int |  |  |
| `Channel` | character varying(10) |  |  |
| `CreatedAt` | timestamptz |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `FailureCode` | character varying(60) |  |  |
| `Kind` | character varying(20) |  |  |
| `NextAttemptAt` | timestamptz | yes |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `ProviderRef` | character varying(80) |  |  |
| `SendAt` | timestamptz |  |  |
| `SourceEventId` | guid |  |  |
| `Status` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UpdatedAt` | timestamptz |  |  |

</details>

<details><summary><code>notifications.Attempts</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `At` | timestamptz |  |  |
| `Code` | character varying(60) |  |  |
| `NotificationId` | guid |  | id of `notifications.Notifications` |
| `Outcome` | character varying(20) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>notifications.Preferences</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | `tenancy.Tenants` |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `Changes` | bool |  |  |
| `Confirmation` | bool |  |  |
| `Email` | bool |  |  |
| `QuietEnd` | time |  |  |
| `QuietStart` | time |  |  |
| `Reminder24h` | bool |  |  |
| `Reminder2h` | bool |  |  |
| `SenderName` | character varying(60) |  |  |
| `Sms` | bool |  |  |

</details>

<details><summary><code>notifications.StaffNotifications</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `Day` | date | yes |  |
| `DedupeKey` | character varying(80) |  |  |
| `Detail` | int | yes |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Kind` | character varying(30) |  |  |
| `PushedAt` | timestamptz | yes |  |
| `RefId` | guid | yes |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>notifications.StaffNotificationReads</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `NotificationId` | guid |  |  |
| `UserId` | guid |  |  |
| `ReadAt` | timestamptz |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

### Audit (schema `audit`, 1 table)

```mermaid
erDiagram
  AuditEvents {
    guid Id PK
    guid ActorUserId "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid PatientId "id of patients.Patients"
  }
  identity_Users {
    guid Id PK "other module"
  }
  patients_Patients {
    guid Id PK "other module"
  }
  tenancy_Facilities {
    guid Id PK "other module"
  }
  identity_Users |o..o{ AuditEvents : "ActorUserId"
  tenancy_Facilities |o..o{ AuditEvents : "FacilityId"
  patients_Patients |o..o{ AuditEvents : "PatientId"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `AuditEvents` | 15 | Id | append-only ledger; tenant-scoped |

<details><summary><code>audit.AuditEvents</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Action` | character varying(64) |  |  |
| `ActorUserId` | guid | yes | id of `identity.Users` |
| `ClientIp` | character varying(45) |  |  |
| `CorrelationId` | character varying(64) |  |  |
| `Detail` | character varying(256) |  |  |
| `FacilityId` | guid | yes | id of `tenancy.Facilities` |
| `OccurredAt` | timestamptz |  |  |
| `Outcome` | character varying(16) |  |  |
| `PatientId` | guid | yes | id of `patients.Patients` |
| `Purpose` | character varying(32) |  |  |
| `ResourceId` | guid | yes |  |
| `ResourceType` | character varying(64) |  |  |
| `Role` | character varying(32) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

### Leads (schema `leads`, 2 tables)

```mermaid
erDiagram
  DemoRequests {
    guid Id PK
  }
  Waitlist {
    guid Id PK
  }
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `DemoRequests` | 12 | Id |  |
| `Waitlist` | 8 | Id |  |

<details><summary><code>leads.DemoRequests</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ConsentedAt` | timestamptz | yes |  |
| `Country` | character varying(5) |  |  |
| `Email` | character varying(254) |  |  |
| `Message` | character varying(1000) |  |  |
| `Name` | character varying(100) |  |  |
| `NoticeVersion` | character varying(20) |  |  |
| `Organisation` | character varying(150) |  |  |
| `Phone` | character varying(20) |  |  |
| `PreferredAt` | timestamptz | yes |  |
| `ReceivedAt` | timestamptz |  |  |
| `Role` | character varying(100) |  |  |

</details>

<details><summary><code>leads.Waitlist</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ConsentedAt` | timestamptz | yes |  |
| `Country` | character varying(2) |  |  |
| `Email` | character varying(254) |  |  |
| `Name` | character varying(100) |  |  |
| `NoticeVersion` | character varying(20) |  |  |
| `Phone` | character varying(20) |  |  |
| `ReceivedAt` | timestamptz |  |  |

</details>

### Billing (schema `billing`, 12 tables)

```mermaid
erDiagram
  BillingDocuments {
    guid Id PK
    guid CreditNoteId FK "FK to CreditNotes"
    guid FacilityId "id of tenancy.Facilities"
    guid InvoiceId FK "FK to Invoices"
    guid IssuedBy "id of identity.Users"
  }
  Settings {
    guid TenantId PK "id of tenancy.Tenants"
    guid ChangedBy "id of identity.Users"
  }
  CashAdjustments {
    guid Id PK
    guid CreatedBy "id of identity.Users"
    guid SessionId FK "FK to CashSessions"
  }
  CashSessions {
    guid Id PK
    guid ConfirmedBy "id of identity.Users"
    guid CountedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid OpenedBy "id of identity.Users"
  }
  CreditNotes {
    guid Id PK
    guid CashSessionId FK "FK to CashSessions"
    guid CreatedBy "id of identity.Users"
    guid FacilityId "id of tenancy.Facilities"
    guid InvoiceId FK "FK to Invoices"
  }
  DocSequences {
    guid Id PK
  }
  Invoices {
    guid Id PK
    guid AppointmentId "id of scheduling.Appointments"
    guid ChangedBy "id of identity.Users"
    guid CreatedBy "id of identity.Users"
    guid DoctorId "id of tenancy.Memberships"
    guid FacilityId "id of tenancy.Facilities"
    guid PatientId "id of patients.Patients"
  }
  InvoiceLines {
    guid Id PK
    guid InvoiceId FK "FK to Invoices"
    guid PriceVersionId FK "FK to PriceVersions"
    guid ServiceId FK "FK to Services"
  }
  Payments {
    guid Id PK
    guid CashSessionId FK "FK to CashSessions"
    guid InvoiceId FK "FK to Invoices"
    guid RecordedBy "id of identity.Users"
  }
  PriceVersions {
    guid Id PK
    guid CreatedBy "id of identity.Users"
    guid DoctorId "id of tenancy.Memberships"
    guid ServiceId FK "FK to Services"
  }
  ProviderEvents {
    guid TenantId PK "id of tenancy.Tenants"
    charactervarying Provider PK
    charactervarying EventId PK
  }
  Services {
    guid Id PK
    guid ChangedBy "id of identity.Users"
    guid CreatedBy "id of identity.Users"
  }
  identity_Users {
    guid Id PK "other module"
  }
  patients_Patients {
    guid Id PK "other module"
  }
  scheduling_Appointments {
    guid Id PK "other module"
  }
  tenancy_Facilities {
    guid Id PK "other module"
  }
  tenancy_Memberships {
    guid Id PK "other module"
  }
  CreditNotes |o--o{ BillingDocuments : "CreditNoteId"
  Invoices ||--o{ BillingDocuments : "InvoiceId"
  tenancy_Facilities ||..o{ BillingDocuments : "FacilityId"
  identity_Users ||..o{ BillingDocuments : "IssuedBy"
  identity_Users |o..o{ Settings : "ChangedBy"
  CashSessions ||--o{ CashAdjustments : "SessionId"
  identity_Users |o..o{ CashAdjustments : "CreatedBy"
  identity_Users |o..o{ CashSessions : "ConfirmedBy"
  identity_Users |o..o{ CashSessions : "CountedBy"
  tenancy_Facilities ||..o{ CashSessions : "FacilityId"
  identity_Users |o..o{ CashSessions : "OpenedBy"
  CashSessions |o--o{ CreditNotes : "CashSessionId"
  Invoices ||--o{ CreditNotes : "InvoiceId"
  identity_Users |o..o{ CreditNotes : "CreatedBy"
  tenancy_Facilities ||..o{ CreditNotes : "FacilityId"
  scheduling_Appointments |o..o{ Invoices : "AppointmentId"
  identity_Users |o..o{ Invoices : "ChangedBy"
  identity_Users |o..o{ Invoices : "CreatedBy"
  tenancy_Memberships |o..o{ Invoices : "DoctorId"
  tenancy_Facilities ||..o{ Invoices : "FacilityId"
  patients_Patients ||..o{ Invoices : "PatientId"
  Invoices ||--o{ InvoiceLines : "InvoiceId"
  PriceVersions ||--o{ InvoiceLines : "PriceVersionId"
  Services ||--o{ InvoiceLines : "ServiceId"
  CashSessions |o--o{ Payments : "CashSessionId"
  Invoices ||--o{ Payments : "InvoiceId"
  identity_Users |o..o{ Payments : "RecordedBy"
  Services ||--o{ PriceVersions : "ServiceId"
  identity_Users |o..o{ PriceVersions : "CreatedBy"
  tenancy_Memberships |o..o{ PriceVersions : "DoctorId"
  identity_Users |o..o{ Services : "ChangedBy"
  identity_Users |o..o{ Services : "CreatedBy"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `BillingDocuments` | 13 | Id | tenant-scoped |
| `Settings` | 12 | TenantId | tenant-scoped |
| `CashAdjustments` | 7 | Id | tenant-scoped |
| `CashSessions` | 17 | Id | tenant-scoped |
| `CreditNotes` | 13 | Id | tenant-scoped |
| `DocSequences` | 7 | Id | tenant-scoped |
| `Invoices` | 25 | Id | tenant-scoped |
| `InvoiceLines` | 16 | Id | tenant-scoped |
| `Payments` | 14 | Id | tenant-scoped |
| `PriceVersions` | 9 | Id | tenant-scoped |
| `ProviderEvents` | 5 | TenantId, Provider, EventId | tenant-scoped |
| `Services` | 16 | Id | tenant-scoped |

<details><summary><code>billing.BillingDocuments</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `BlobKey` | character varying(100) |  |  |
| `CreditNoteId` | guid | yes | FK to `CreditNote` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `InvoiceId` | guid |  | FK to `Invoice` |
| `IssuedAt` | timestamptz |  |  |
| `IssuedBy` | guid |  | id of `identity.Users` |
| `Kind` | character varying(10) |  |  |
| `Layout` | character varying(10) |  |  |
| `Number` | character varying(32) |  |  |
| `PaidMinor` | bigint |  |  |
| `Sha256` | character(64) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>billing.Settings</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | `tenancy.Tenants` |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `CreditNotePrefix` | character varying(16) |  |  |
| `DiscountReasons` | text[] |  |  |
| `InvoicePrefix` | character varying(16) |  |  |
| `MaxDiscountPercent` | int |  |  |
| `PaymentLinkExpiryMinutes` | int |  |  |
| `PaymentMethods` | text[] |  |  |
| `ReceiptPrefix` | character varying(16) |  |  |
| `RefundApprovalAboveMinor` | bigint |  |  |
| `xmin` | xid |  |  |

</details>

<details><summary><code>billing.CashAdjustments</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AmountMinor` | bigint |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `Reason` | character varying(200) |  |  |
| `SessionId` | guid |  | FK to `CashSession` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>billing.CashSessions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ClosedAt` | timestamptz | yes |  |
| `ConfirmedBy` | guid | yes | id of `identity.Users` |
| `CountedAt` | timestamptz | yes |  |
| `CountedBy` | guid | yes | id of `identity.Users` |
| `CountedMinor` | bigint | yes |  |
| `Currency` | character(3) |  |  |
| `ExpectedMinor` | bigint | yes |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `Note` | character varying(200) |  |  |
| `OpenedAt` | timestamptz |  |  |
| `OpenedBy` | guid | yes | id of `identity.Users` |
| `OpeningFloatMinor` | bigint |  |  |
| `State` | character varying(24) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `VarianceMinor` | bigint | yes |  |
| `xmin` | xid |  |  |

</details>

<details><summary><code>billing.CreditNotes</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AmountMinor` | bigint |  |  |
| `CashSessionId` | guid | yes | FK to `CashSession` |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `Currency` | character(3) |  |  |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `InvoiceId` | guid |  | FK to `Invoice` |
| `Method` | character varying(16) |  |  |
| `Number` | character varying(32) |  |  |
| `Reason` | character varying(200) |  |  |
| `Reference` | character varying(40) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>billing.DocSequences</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CountryCode` | character(2) |  |  |
| `DocumentType` | character varying(20) |  |  |
| `FinancialYear` | character varying(5) |  |  |
| `NextNumber` | bigint |  |  |
| `Prefix` | character varying(16) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>billing.Invoices</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AppointmentId` | guid | yes | id of `scheduling.Appointments` |
| `CancelReason` | character varying(200) |  |  |
| `CancelledAt` | timestamptz | yes |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `Currency` | character(3) |  |  |
| `DiscountMinor` | bigint |  |  |
| `DiscountReason` | character varying(200) |  |  |
| `DoctorId` | guid | yes | id of `tenancy.Memberships` |
| `FacilityId` | guid |  | id of `tenancy.Facilities` |
| `IssuedAt` | timestamptz | yes |  |
| `Number` | character varying(32) |  |  |
| `PaidMinor` | bigint |  |  |
| `PatientId` | guid |  | id of `patients.Patients` |
| `RefundedMinor` | bigint |  |  |
| `RoundOffMinor` | bigint |  |  |
| `State` | character varying(12) |  |  |
| `SubtotalMinor` | bigint |  |  |
| `TaxMinor` | bigint |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `TotalMinor` | bigint |  |  |
| `xmin` | xid |  |  |

</details>

<details><summary><code>billing.InvoiceLines</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AmountMinor` | bigint |  |  |
| `CreatedAt` | timestamptz |  |  |
| `Description` | character varying(200) |  |  |
| `GstRateBasisPoints` | int | yes |  |
| `InvoiceId` | guid |  | FK to `Invoice` |
| `PriceVersionId` | guid |  | FK to `PriceVersion` |
| `Quantity` | int |  |  |
| `Sac` | character(6) |  |  |
| `ServiceId` | guid |  | FK to `Service` |
| `SourceId` | guid | yes |  |
| `Suggested` | bool |  |  |
| `TaxMinor` | bigint |  |  |
| `TaxTreatment` | character varying(10) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `UnitMinor` | bigint |  |  |

</details>

<details><summary><code>billing.Payments</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AmountMinor` | bigint |  |  |
| `CashSessionId` | guid | yes | FK to `CashSession` |
| `ConfirmedAt` | timestamptz | yes |  |
| `InvoiceId` | guid |  | FK to `Invoice` |
| `LinkUrl` | character varying(200) |  |  |
| `Method` | character varying(16) |  |  |
| `ProviderLinkId` | character varying(40) |  |  |
| `ProviderPaymentId` | character varying(40) |  |  |
| `RecordedAt` | timestamptz |  |  |
| `RecordedBy` | guid | yes | id of `identity.Users` |
| `Reference` | character varying(40) |  |  |
| `State` | character varying(12) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>billing.PriceVersions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AmountMinor` | bigint |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `Currency` | character(3) |  |  |
| `DoctorId` | guid | yes | id of `tenancy.Memberships` |
| `EffectiveFrom` | timestamptz |  |  |
| `ServiceId` | guid |  | FK to `Service` |
| `TenantId` | guid |  | `tenancy.Tenants` |

</details>

<details><summary><code>billing.ProviderEvents</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `TenantId` | guid |  | `tenancy.Tenants` |
| `Provider` | character varying(16) |  |  |
| `EventId` | character varying(64) |  |  |
| `ReceivedAt` | timestamptz |  |  |
| `Type` | character varying(64) |  |  |

</details>

<details><summary><code>billing.Services</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ArchivedAt` | timestamptz | yes |  |
| `Category` | character varying(20) |  |  |
| `ChangedAt` | timestamptz |  |  |
| `ChangedBy` | guid | yes | id of `identity.Users` |
| `Code` | character varying(20) |  |  |
| `ConsultationKind` | character varying(10) |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedBy` | guid | yes | id of `identity.Users` |
| `DurationMinutes` | int | yes |  |
| `GstRateBasisPoints` | int | yes |  |
| `Name` | character varying(200) |  |  |
| `Sac` | character(6) |  |  |
| `TaxTreatment` | character varying(10) |  |  |
| `TenantId` | guid |  | `tenancy.Tenants` |
| `xmin` | xid |  |  |

</details>

### Platform (schema `platform`, 7 tables)

```mermaid
erDiagram
  KeyLinks {
    guid Id PK
    guid MemberId FK "FK to Members"
  }
  PlanPrices {
    guid PlanVersionId PK, FK "FK to PlanVersions"
    character Country PK
  }
  PlanVersions {
    guid Id PK
    guid CreatedByMemberId FK "FK to Members"
  }
  AuditEntries {
    guid Id PK
  }
  Members {
    guid Id PK
  }
  Sessions {
    guid Id PK
    guid MemberId FK "FK to Members"
  }
  SecurityKeys {
    guid Id PK
    guid MemberId FK "FK to Members"
  }
  Members ||--o{ KeyLinks : "MemberId"
  PlanVersions ||--o{ PlanPrices : "PlanVersionId"
  Members |o--o{ PlanVersions : "CreatedByMemberId"
  Members ||--o{ Sessions : "MemberId"
  Members ||--o{ SecurityKeys : "MemberId"
```

| Table | Columns | Primary key | Notes |
|---|---|---|---|
| `KeyLinks` | 8 | Id |  |
| `PlanPrices` | 6 | PlanVersionId, Country |  |
| `PlanVersions` | 14 | Id |  |
| `AuditEntries` | 12 | Id |  |
| `Members` | 11 | Id |  |
| `Sessions` | 8 | Id |  |
| `SecurityKeys` | 8 | Id |  |

<details><summary><code>platform.KeyLinks</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `ExpiresAt` | timestamptz |  |  |
| `IssuedAt` | timestamptz |  |  |
| `IssuedBy` | guid |  |  |
| `MemberId` | guid |  | FK to `PlatformMember` |
| `Purpose` | character varying(16) |  |  |
| `TokenHash` | bytes |  |  |
| `UsedAt` | timestamptz | yes |  |

</details>

<details><summary><code>platform.PlanPrices</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `PlanVersionId` | guid |  | FK to `PlanVersion` |
| `Country` | character(2) |  |  |
| `AssistMonthly` | bigint | yes |  |
| `Currency` | character(3) |  |  |
| `Monthly` | bigint | yes |  |
| `Yearly` | bigint | yes |  |

</details>

<details><summary><code>platform.PlanVersions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AssistVisitsPerDoctorMonth` | int | yes |  |
| `Code` | character varying(32) |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CreatedByMemberId` | guid | yes | FK to `PlatformMember` |
| `Custom` | bool |  |  |
| `Doctors` | int | yes |  |
| `Features` | text[] |  |  |
| `Locations` | int | yes |  |
| `PerDoctor` | bool |  |  |
| `Reason` | character varying(500) |  |  |
| `Staff` | int | yes |  |
| `TrialDays` | int |  |  |
| `Version` | int |  |  |

</details>

<details><summary><code>platform.AuditEntries</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `Action` | character varying(64) |  |  |
| `ActorMemberId` | guid | yes |  |
| `ClientIp` | character varying(45) |  |  |
| `CorrelationId` | character varying(64) |  |  |
| `Detail` | character varying(64) |  |  |
| `OccurredAt` | timestamptz |  |  |
| `Reason` | character varying(500) |  |  |
| `ResourceId` | guid | yes |  |
| `ResourceType` | character varying(64) |  |  |
| `SubjectName` | character varying(200) |  |  |
| `SubjectTenantId` | guid | yes |  |

</details>

<details><summary><code>platform.Members</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `AccessEndsOn` | date | yes |  |
| `DisplayName` | character varying(100) |  |  |
| `Email` | character varying(254) |  |  |
| `InvitedAt` | timestamptz |  |  |
| `InvitedBy` | guid | yes |  |
| `Issuer` | character varying(256) |  |  |
| `LastActiveAt` | timestamptz | yes |  |
| `RemovedAt` | timestamptz | yes |  |
| `Role` | character varying(16) |  |  |
| `Subject` | character varying(256) |  |  |

</details>

<details><summary><code>platform.Sessions</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `KeyLinkId` | guid | yes |  |
| `KeyVerifiedAt` | timestamptz | yes |  |
| `LastSeenAt` | timestamptz |  |  |
| `MemberId` | guid |  | FK to `PlatformMember` |
| `PendingCeremony` | character varying(8000) |  |  |
| `RevokedAt` | timestamptz | yes |  |

</details>

<details><summary><code>platform.SecurityKeys</code> columns</summary>

| Column | Type | Null | Links to |
|---|---|---|---|
| `Id` | guid |  |  |
| `CreatedAt` | timestamptz |  |  |
| `CredentialId` | bytes |  |  |
| `LastUsedAt` | timestamptz | yes |  |
| `MemberId` | guid |  | FK to `PlatformMember` |
| `PublicKey` | bytes |  |  |
| `RevokedAt` | timestamptz | yes |  |
| `SignCount` | bigint |  |  |

</details>

## 5. Whole application: built and planned

From `docs/03-architecture/data-model.md` (areas A to D). "Built" means a table exists in the snapshots; some are narrower than the plan.

| Area | Planned entity | Status | Built as |
|---|---|---|---|
| A · Tenant, practice, PMS, billing | `TENANT` | built | `tenancy.Tenants` |
| A · Tenant, practice, PMS, billing | `FACILITY` | built | `tenancy.Facilities` |
| A · Tenant, practice, PMS, billing | `DEPARTMENT` | not built | |
| A · Tenant, practice, PMS, billing | `USER` | built | `identity.Users` |
| A · Tenant, practice, PMS, billing | `MEMBERSHIP` | built | `tenancy.Memberships` |
| A · Tenant, practice, PMS, billing | `ROLE` | partly built | `tenancy.CustomRoles` (custom roles only; the built-in roles are in code (RoleMatrix)) |
| A · Tenant, practice, PMS, billing | `ROLE_PERMISSION` | not built | |
| A · Tenant, practice, PMS, billing | `CLINICIAN_PROFILE` | built | `tenancy.DoctorProfiles` |
| A · Tenant, practice, PMS, billing | `CLINICIAN_LICENCE` | built | `tenancy.DoctorLicences` |
| A · Tenant, practice, PMS, billing | `SCHEDULE_TEMPLATE` | built | `scheduling.Templates` |
| A · Tenant, practice, PMS, billing | `LEAVE` | partly built | `scheduling.ScheduleExceptions` (also holds extra sessions and shortened days) |
| A · Tenant, practice, PMS, billing | `HOLIDAY` | built | `tenancy.Closures` |
| A · Tenant, practice, PMS, billing | `PATIENT` | built | `patients.Patients` |
| A · Tenant, practice, PMS, billing | `PATIENT_IDENTIFIER` | built | `patients.Identifiers` |
| A · Tenant, practice, PMS, billing | `PATIENT_RELATIONSHIP` | built | `patients.Relationships` |
| A · Tenant, practice, PMS, billing | `PAYER_COVERAGE` | built | `patients.PayerCoverages` |
| A · Tenant, practice, PMS, billing | `CONSENT_RECEIPT` | partly built | `patients.ConsentReceipts` (registration consents; the per-encounter recording consent in area C is not built) |
| A · Tenant, practice, PMS, billing | `SCHEDULE_SLOT` | built | `scheduling.ScheduleSlots` |
| A · Tenant, practice, PMS, billing | `APPOINTMENT` | built | `scheduling.Appointments` |
| A · Tenant, practice, PMS, billing | `WAITLIST_ENTRY` | built | `scheduling.Waitlist` |
| A · Tenant, practice, PMS, billing | `QUEUE_TOKEN` | built | `scheduling.QueueTokens` |
| A · Tenant, practice, PMS, billing | `SERVICE_CATALOGUE` | built | `billing.Services` |
| A · Tenant, practice, PMS, billing | `PRICE_VERSION` | built | `billing.PriceVersions` |
| A · Tenant, practice, PMS, billing | `PACKAGE` | not built | |
| A · Tenant, practice, PMS, billing | `INVOICE` | built | `billing.Invoices` |
| A · Tenant, practice, PMS, billing | `INVOICE_LINE` | built | `billing.InvoiceLines` |
| A · Tenant, practice, PMS, billing | `PAYMENT` | built | `billing.Payments` |
| A · Tenant, practice, PMS, billing | `PAYMENT_SPLIT` | not built | |
| A · Tenant, practice, PMS, billing | `DOC_SEQUENCE` | partly built | `billing.DocSequences` (numbering only; invoices and payments are not built) |
| A · Tenant, practice, PMS, billing | `PACKAGE_ENROLMENT` | not built | |
| A · Tenant, practice, PMS, billing | `REDEMPTION` | not built | |
| A · Tenant, practice, PMS, billing | `DUE` | not built | |
| A · Tenant, practice, PMS, billing | `STATEMENT` | not built | |
| A · Tenant, practice, PMS, billing | `CASH_SESSION` | built | `billing.CashSessions` |
| A · Tenant, practice, PMS, billing | `CLAIM` | not built | |
| A · Tenant, practice, PMS, billing | `ELIGIBILITY_CHECK` | not built | |
| A · Tenant, practice, PMS, billing | `PRIOR_AUTH` | not built | |
| A · Tenant, practice, PMS, billing | `REMITTANCE` | not built | |
| A · Tenant, practice, PMS, billing | `CLAIM_RESUBMISSION` | not built | |
| B · EMR, clinical authority | `ENCOUNTER` | built | `encounters.Encounters` |
| B · EMR, clinical authority | `OBSERVATION` | built | `encounters.Observations` |
| B · EMR, clinical authority | `PROBLEM` | built | `encounters.Problems` |
| B · EMR, clinical authority | `ALLERGY` | built | `encounters.Allergies` |
| B · EMR, clinical authority | `MEDICATION_STATEMENT` | built | `encounters.MedicationStatements` |
| B · EMR, clinical authority | `CLINICAL_NOTE` | not built | |
| B · EMR, clinical authority | `NOTE_VERSION` | not built | |
| B · EMR, clinical authority | `CLINICIAN_SIGNATURE` | not built | |
| B · EMR, clinical authority | `CLINICAL_ORDER` | built | `prescribing.Orders` |
| B · EMR, clinical authority | `CLINICAL_RESULT` | not built | |
| B · EMR, clinical authority | `PRESCRIPTION` | partly built | `prescribing.AuthorisedPrescriptions` (each authorisation is an append-only version holding its lines; printed copies in prescribing.PrescriptionPdfs) |
| B · EMR, clinical authority | `PRESCRIPTION_ITEM` | partly built | `prescribing.PrescriptionItems` (draft lines; the authorised lines are frozen in prescribing.AuthorisedPrescriptions (MDV-P2-017)) |
| B · EMR, clinical authority | `REFERRAL` | built | `prescribing.Referrals` |
| B · EMR, clinical authority | `PHARMACY_DISPATCH` | partly built | `prescribing.PharmacyDispatchEvents` (one append-only row per state with its actor; the secure link it rides on is prescribing.RxShares (MDV-P2-020)) |
| B · EMR, clinical authority | `FORMULARY_ITEM` | built | `prescribing.FormularyItems` |
| B · EMR, clinical authority | `ORDER_SET` | built | `prescribing.OrderSets` |
| B · EMR, clinical authority | `CLINICAL_DOCUMENT` | built | `encounters.ClinicalDocuments` |
| B · EMR, clinical authority | `DOCUMENT_PROVENANCE` | not built | |
| B · EMR, clinical authority | `EXTERNAL_RECORD_LINK` | not built | |
| C · Consent, capture, AI | `CONSENT_RECEIPT` | not built | |
| C · Consent, capture, AI | `ENCOUNTER_PARTICIPANT` | not built | |
| C · Consent, capture, AI | `DEVICE` | not built | |
| C · Consent, capture, AI | `DEVICE_PAIRING` | not built | |
| C · Consent, capture, AI | `RECORDING_SESSION` | not built | |
| C · Consent, capture, AI | `AUDIO_CHUNK` | not built | |
| C · Consent, capture, AI | `TRANSCRIPT` | not built | |
| C · Consent, capture, AI | `TRANSCRIPT_SEGMENT` | not built | |
| C · Consent, capture, AI | `SPEAKER_LABEL` | not built | |
| C · Consent, capture, AI | `AI_JOB` | not built | |
| C · Consent, capture, AI | `AI_RUN` | not built | |
| C · Consent, capture, AI | `NOTE_DRAFT` | not built | |
| C · Consent, capture, AI | `EVIDENCE_LINK` | not built | |
| D · Care, portal, integration, audit | `CARE_PLAN` | not built | |
| D · Care, portal, integration, audit | `CARE_TASK` | not built | |
| D · Care, portal, integration, audit | `CARE_TASK_EVENT` | not built | |
| D · Care, portal, integration, audit | `INBOX_ITEM` | not built | |
| D · Care, portal, integration, audit | `REVIEW_ACKNOWLEDGEMENT` | not built | |
| D · Care, portal, integration, audit | `MESSAGE_THREAD` | not built | |
| D · Care, portal, integration, audit | `MESSAGE` | not built | |
| D · Care, portal, integration, audit | `NOTIFICATION` | partly built | `notifications.Notifications` (patient messages only; staff notifications are separate tables) |
| D · Care, portal, integration, audit | `NOTIFICATION_ATTEMPT` | built | `notifications.Attempts` |
| D · Care, portal, integration, audit | `PORTAL_ACCESS` | not built | |
| D · Care, portal, integration, audit | `PORTAL_PROXY` | not built | |
| D · Care, portal, integration, audit | `INTEGRATION_CONNECTION` | not built | |
| D · Care, portal, integration, audit | `EXTERNAL_PATIENT_MAP` | not built | |
| D · Care, portal, integration, audit | `EXTERNAL_RESOURCE_MAP` | not built | |
| D · Care, portal, integration, audit | `INTEGRATION_MESSAGE` | not built | |
| D · Care, portal, integration, audit | `DELIVERY` | not built | |
| D · Care, portal, integration, audit | `INTEGRATION_ATTEMPT` | not built | |
| D · Care, portal, integration, audit | `AUDIT_EVENT` | built | `audit.AuditEvents` |
| D · Care, portal, integration, audit | `OUTBOX_EVENT` | built | `scheduling.OutboxEvents` |

Tables that exist but were added while building (not named in the plan): `billing.BillingDocuments`, `billing.CashAdjustments`, `billing.CreditNotes`, `billing.ProviderEvents`, `billing.Settings`, `encounters.CareChecks`, `encounters.CareGoals`, `encounters.CareTargets`, `encounters.ClinicNoteTemplates`, `encounters.ConsultNotes`, `encounters.DentalConsents`, `encounters.DentalEstimateAcceptances`, `encounters.DentalFindings`, `encounters.DentalHistoryChecks`, `encounters.DentalPlanItems`, `encounters.DentalStagesDone`, `encounters.DoctorNoteTemplates`, `encounters.EncounterHandovers`, `encounters.GeriatricAssessments`, `encounters.HistoryEntries`, `encounters.Immunisations`, `encounters.IntakeEscalations`, `encounters.Intakes`, `encounters.MedicationDecisions`, `encounters.MedicationReconciliations`, `encounters.MilestoneResponses`, `encounters.OutboxEvents`, `encounters.PregnancyEpisodes`, `encounters.PregnancyRuledOuts`, `encounters.SignedNotePdfs`, `encounters.SignedNoteVersions`, `identity.OnboardingDrafts`, `identity.PatientSessions`, `identity.Sessions`, `identity.SmsSignIns`, `leads.DemoRequests`, `leads.Waitlist`, `notifications.Preferences`, `notifications.StaffNotificationReads`, `notifications.StaffNotifications`, `patients.DataKeys`, `patients.MergeRequests`, `platform.AuditEntries`, `platform.KeyLinks`, `platform.Members`, `platform.PlanPrices`, `platform.PlanVersions`, `platform.SecurityKeys`, `platform.Sessions`, `prescribing.FormularyBrands`, `prescribing.PrescriptionCancellations`, `prescribing.PrescriptionDiscards`, `prescribing.PrescriptionPdfs`, `prescribing.PrintedPapers`, `prescribing.ReferralEvents`, `prescribing.RxAdvice`, `prescribing.RxAlertOverrides`, `prescribing.RxLayoutApprovals`, `prescribing.RxShareCodes`, `prescribing.RxShares`, `scheduling.AppointmentReschedules`, `scheduling.BookingConflicts`, `scheduling.MetricBaselines`, `scheduling.OutboxTenants`, `scheduling.QueueDisplays`, `scheduling.Resources`, `scheduling.SlotHolds`, `scheduling.VisitStatusEvents`, `tenancy.AccessRequests`, `tenancy.AccessReviewDecisions`, `tenancy.AccessReviews`, `tenancy.FeatureFlags`, `tenancy.FeatureReleases`, `tenancy.Invitations`, `tenancy.OperatingHours`, `tenancy.OrganisationDocuments`, `tenancy.OrganisationRequests`, `tenancy.PracticeDefaults`, `tenancy.Profiles`, `tenancy.SettingsChanges`, `tenancy.TenantIndex`, `tenancy.TermsAcceptances`.

**Counts:** 125 tables across 11 schemas; 43 of 90 planned entities are built; 82 tables were added during the build.

## 6. Rules the model follows

- **Tenant isolation:** 110 of 125 tables carry `TenantId` (EF query filter plus PostgreSQL forced row-level security on `medvya.tenant_id`). Without `TenantId`: `identity.OnboardingDrafts`, `identity.PatientSessions`, `identity.SmsSignIns`, `identity.Users`, `leads.DemoRequests`, `leads.Waitlist`, `platform.AuditEntries`, `platform.KeyLinks`, `platform.Members`, `platform.PlanPrices`, `platform.PlanVersions`, `platform.SecurityKeys`, `platform.Sessions`, `tenancy.FeatureReleases`, `tenancy.Tenants`. (`TenantId` present is not proof the row-level-security policy covers the table; see `docs/03-architecture/database-security.md`.)
- **Append-only ledgers:** `audit.AuditEvents`, `encounters.SignedNotePdfs`, `encounters.SignedNoteVersions`, `patients.ConsentReceipts`, `prescribing.AuthorisedPrescriptions`, `prescribing.PharmacyDispatchEvents`, `prescribing.PrescriptionPdfs`, `prescribing.PrintedPapers`, `prescribing.RxLayoutApprovals`, `prescribing.RxShares`, `tenancy.TermsAcceptances` (hash-chained, MDV-P0-036; each also has ChainSeq, PrevHash and RowHash added by `LedgerSql`, outside the EF model).
- **No cross-module foreign keys:** modules link by id and through application services (AGENTS.md 3.1).
- **Country data plane:** one deployment and one database per country (ADR-003); this diagram is the same in each.
- **Money** is integer minor units plus an ISO currency; **time** is `timestamptz` in UTC (AGENTS.md 3.4, 3.5).
