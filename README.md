# Inventory Control System — Windows Server Infrastructure & Active Directory Integration

![Platform](https://img.shields.io/badge/Platform-Windows%20Server-0078D4) ![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-8.0-512BD4) ![Database](https://img.shields.io/badge/SQL%20Server-2025-CC2927) ![Identity](https://img.shields.io/badge/Authentication-LDAPS-0078D4) ![Access Control](https://img.shields.io/badge/Authorization-RBAC-168A65) ![Status](https://img.shields.io/badge/Environment-Operational%20Lab-168A65)

> A hands-on Windows infrastructure and application deployment project integrating a domain-joined ASP.NET Core MVC application with Active Directory, IIS, SQL Server and role-based access control.

**Project type:** Infrastructure engineering / system administration / application deployment lab  
**Deployment model:** Three virtual servers, manual IIS deployment  
**Project status:** Core lab operational; production hardening and full acceptance testing remain outstanding.

## Table of contents

- [Overview and objectives](#overview-and-objectives)
- [My contributions](#my-contributions)
- [Infrastructure architecture](#infrastructure-architecture)
- [Technology stack](#technology-stack)
- [Network and Active Directory](#network-and-active-directory)
- [Service accounts and SQL Server](#service-accounts-and-sql-server)
- [IIS hosting and application deployment](#iis-hosting-and-application-deployment)
- [LDAPS authentication](#ldaps-authentication)
- [Role-based access control](#role-based-access-control)
- [Source code changes](#source-code-changes)
- [Reproducing the environment](#reproducing-the-environment)
- [Operational verification](#operational-verification)
- [Troubleshooting and incident recovery](#troubleshooting-and-incident-recovery)
- [Security considerations and limitations](#security-considerations-and-limitations)
- [Lessons learned](#lessons-learned)
- [Credits and license](#credits-and-license)

## Overview and objectives

The objective was to turn an existing inventory management application into an operational, domain-integrated Windows lab. Instead of hosting the application, directory and database on a single machine, I separated their responsibilities across three virtual servers. I configured the supporting network and directory services, deployed the ASP.NET Core application to IIS, integrated SQL Server using Windows Authentication, and implemented AD-backed sign-in and application authorization.

The application manages products and categories. Its existing MVC and Entity Framework Core architecture provided the starting point for the integration. My work focused on infrastructure, deployment, application authentication and authorization changes, and troubleshooting rather than writing the original inventory application from scratch.

The result demonstrates:

- Centralized identity management through Active Directory Domain Services (AD DS).
- Domain-aware DNS resolution and communication between separate application and database servers.
- Dedicated service identities instead of running the application as a system administrator.
- Persistent data storage in SQL Server 2025, including ASP.NET Identity users and roles.
- LDAP authentication over TLS (LDAPS) and application role mapping from AD security groups.
- Role-aware user interfaces and server-side authorization for product-management operations.
- Manual build, release staging, IIS deployment, troubleshooting and recovery procedures.

Jenkins, automated CI/CD and containerization were outside the final implementation scope. The upstream application contains some container-related files, but those are not evidence that I implemented a container deployment.

## My contributions

| Area | Work performed |
| --- | --- |
| Infrastructure | Prepared three virtual machines and assigned separate directory, web and database roles. |
| Networking | Configured static addressing on the lab network, internal DNS, domain joining and service connectivity. |
| Active Directory | Created organizational units, application test accounts, security groups and service accounts. |
| Certificate services | Configured AD CS in the lab and established certificate trust for LDAPS on the application server. |
| Database | Installed SQL Server 2025 Developer, enabled TCP/IP, configured database access and worked with the existing EF Core migrations. |
| Web hosting | Installed IIS and the .NET hosting components, configured the site and application pool, and deployed the application. |
| Application integration | Added an LDAP service, modified the login flow, mapped AD groups to application roles and changed SQL provider configuration. |
| Authorization | Restricted controller actions by role and adapted the navigation and product-management controls. |
| Operations | Verified services and identities, diagnosed connectivity and deployment problems, recovered a broken domain secure channel, and restored missing product media. |
| Version control | Prepared a sanitized source copy on the host, preserved upstream Git history and license, and pushed the changes to a private GitHub repository. |

## Infrastructure architecture

```mermaid
flowchart TB
    C[Client browser]
    subgraph LAB[Domain-joined Windows lab]
        A[Application server<br/>IIS + ASP.NET Core 8<br/>Dedicated application pool identity]
        D[Domain controller<br/>AD DS + DNS + AD CS<br/>Users and security groups]
        S[Database server<br/>SQL Server 2025<br/>InventoryControlSystem]
        A -->|LDAPS TCP 636: user authentication and group lookup| D
        A -->|SQL TCP 1433: Windows Authentication| S
        A -.->|DNS and domain services| D
        S -.->|DNS and domain services| D
    end
    C -->|HTTP TCP 8080: lab web access| A
```

The browser communicates with IIS. The application independently validates domain credentials with AD and accesses SQL Server using its application pool service identity. Employee credentials are not used as the SQL connection identity, and AD passwords are not intentionally copied into the application database.

| Server role | Installed / configured components | Responsibilities |
| --- | --- | --- |
| Domain controller | Windows Server, AD DS, DNS, AD CS; DHCP role also present | Directory services, internal name resolution, identity and certificate infrastructure. |
| Application server | Windows Server, IIS, .NET 8 SDK and hosting bundle | ASP.NET Core website, authentication integration and application-level authorization. |
| Database server | Windows Server, SQL Server 2025 Developer, SSMS | Persistent application data and ASP.NET Identity records. |

The lab uses static private IPv4 addresses on a shared subnet. Actual addresses and machine-specific settings are intentionally omitted here. The diagrams use logical server roles rather than exposing environment identifiers. This architecture separates responsibilities but does **not** provide high availability: each role currently has a single server.

**Implementation evidence — Windows Server roles:**

![Server Manager showing AD CS, AD DS, DHCP and DNS roles](docs/screenshots/01-server-roles.png)

The Server Manager capture also shows the three VM tabs. DHCP is installed on the directory server, but this does not establish that DHCP is actively required by the final static-address design.

## Technology stack

| Layer | Technology |
| --- | --- |
| Virtualization | Three Windows Server virtual machines |
| Directory | Active Directory Domain Services, AD-integrated DNS |
| Certificate infrastructure | Active Directory Certificate Services (AD CS), TLS certificates |
| Web server | Internet Information Services (IIS), ASP.NET Core Module |
| Application | C#, ASP.NET Core 8 MVC, Razor Views / Pages |
| Identity | ASP.NET Core Identity, application roles and authentication cookies |
| Directory integration | `System.DirectoryServices.Protocols` 8.0.0, LDAPS |
| Data access | Entity Framework Core 8.0.28 (aligned data-access packages), SQL Server provider |
| Database | SQL Server 2025 Developer, default instance, SSMS |
| Client-side interface | JavaScript, Bootstrap and existing DataTables integration |
| Administration | PowerShell, Server Manager, IIS Manager, AD Users and Computers, SQL Server Configuration Manager, SSMS, LDP |
| Version control | Git, GitHub |

## Network and Active Directory

### Network design

The servers were configured on an internal lab subnet with stable IP addresses. The application and database servers were joined to the AD domain and configured to use the domain controller for DNS. A separate NAT interface was used where needed during setup; it is not a prerequisite for the internal application to operate. The database server does not need Internet access for the deployed application to run.

AD depends on DNS for locating domain controllers and services, including SRV records. Using an unrelated public DNS resolver as the primary resolver on a domain member would interfere with this design.

| Service | Port / protocol | Purpose |
| --- | --- | --- |
| DNS | 53 TCP/UDP | Name resolution and AD service discovery |
| Kerberos | 88 TCP/UDP | Domain authentication |
| LDAP | 389 TCP (UDP also used for discovery) | Directory services and domain discovery |
| LDAPS | 636 TCP | TLS-protected application directory connection |
| SQL Server | 1433 TCP | Application-to-database communication |
| HTTP | 8080 TCP | Lab IIS website binding |
| Kestrel test | 5088 TCP (loopback) | Temporary local debugging endpoint |

These are relevant service ports, not a complete AD firewall rule list. Domain membership also depends on additional Windows protocols, including RPC and SMB. Firewall rules should be scoped to authorized networks and hosts.

### Active Directory structure

The directory organizes test users, security groups and service accounts in separate organizational units (OUs). Additional departmental OUs were created during the infrastructure setup.

```text
Lab domain
├── Inventory Users
│   ├── inv.admin
│   ├── inv.manager
│   ├── inv.staff
│   └── inv.viewer
├── Security Groups
│   ├── GG_Inventory_Admins
│   ├── GG_Inventory_Managers
│   ├── GG_Inventory_Staff
│   └── GG_Inventory_ReadOnly
├── Service Accounts
│   ├── IIS Application
│   └── SQL Engine
└── Departmental OUs
```

OUs organize directory objects and provide a scope for administrative delegation and Group Policy. Security groups represent membership used for access decisions. They are not interchangeable.

**Test user accounts:**

![Four test accounts in the Inventory Users OU](docs/screenshots/02-ad-users.png)

**Global security groups:**

![Four global AD security groups for application role mapping](docs/screenshots/03-ad-security-groups.png)

The screenshots show group and account creation. The individual group membership configuration was also used during application login testing; a listing of groups alone does not prove every membership assignment.

## Service accounts and SQL Server

### Dedicated service identities

The application and database engine use separate domain service accounts. The IIS application pool was configured with a `SpecificUser` identity, and its actual `w3wp.exe` process owner was checked using PowerShell. The SQL engine has a separate service identity, so its operating-system permissions are not conflated with the application's database permissions.

![Separate IIS Application and SQL Engine accounts in Active Directory](docs/screenshots/04-service-accounts.png)

The goal was least-privilege service access. The lab application account was not intentionally granted SQL `sysadmin` or `db_owner`. Its confirmed database memberships were `db_datareader` and `db_datawriter`; these are database-wide data access roles, and a production application should use narrower permissions where practical.

### SQL Server configuration

- SQL Server 2025 Developer, default instance (`MSSQLSERVER`).
- TCP/IP enabled and listening on port `1433`.
- Inbound Windows Firewall rule configured for the SQL port on Domain and Private profiles.
- SQL Server engine configured to run automatically.
- SQL Server Agent left Manual/Stopped because scheduled jobs were not required.
- Database: `InventoryControlSystem`.
- Windows Authentication used for application access.
- Existing EF Core migration history retained; the AD integration did not require redesigning the database schema.

![SQL Server Management Studio connected to the database engine](docs/screenshots/05-sql-engine.png)

SQL Server Developer is intended for development and testing, not production licensing.

### SQL login and database roles

A SQL Server login authorizes a principal to connect to the engine. A database user maps that principal into a particular database. Database roles then grant access within that database. The application identity is a Windows login, rather than a SQL username and password stored in the connection string.

The following captures show the login enabled and the two confirmed database role memberships (identity details redacted):

![Enabled Windows login, with is_disabled equal to zero](docs/screenshots/07-sql-windows-login.png)

![Database user assigned db_datareader and db_datawriter](docs/screenshots/08-sql-database-roles.png)

### Data access and EF Core

The original application uses the repository/unit-of-work pattern and EF Core to access relational data. The integration keeps that architecture and uses the SQL Server provider for both development and deployed environments, replacing the original environment-dependent in-memory demo database behavior.

Key tables include `Products`, `Categories`, `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles` and `__EFMigrationsHistory`. The existing application model and migration history were preserved rather than introducing a second identity schema.

## IIS hosting and application deployment

The application was hosted using IIS on the application server. The .NET 8 SDK was used for building and publishing; the ASP.NET Core Hosting Bundle supplies the components required for IIS hosting.

| IIS configuration | Value |
| --- | --- |
| Website | `InventoryControlSystem` |
| Application pool | `InventoryControlSystemPool` |
| Application pool CLR setting | No Managed Code |
| Pipeline mode | Integrated |
| Pool identity | Dedicated domain service account (SpecificUser) |
| Lab binding | HTTP port 8080 |
| Deployment directory | `C:\Publish\InventoryControlSystem` |

![IIS application pool started, configured with No Managed Code and a dedicated identity](docs/screenshots/06-iis-application-pool.png)

`No Managed Code` is appropriate for ASP.NET Core because IIS does not need to load the traditional .NET Framework CLR through the application pool. ASP.NET Core still runs managed .NET code through the ASP.NET Core Module. Depending on the hosting model, the module hosts the application in the IIS worker process or forwards requests to an out-of-process application server.

### Local testing versus deployed hosting

During development, I used a temporary Kestrel endpoint on loopback to test application changes. It ran from the source tree under the interactive process identity. The IIS website uses its published files and dedicated identity. Changes tested with `dotnet run` are not automatically deployed to IIS; a new publish and deployment is required.

### Release workflow implemented

1. Back up the current IIS deployment directory.
2. Build and publish the updated application in Release configuration to a staging directory.
3. Stop the specific IIS application pool to prevent file locking.
4. Copy updated binaries and resources while preserving environment-specific configuration and uploaded product images.
5. Update deployed configuration deliberately; do not overwrite live configuration with sanitized repository placeholders.
6. Start the application pool and validate the website, authentication and product operations.

Example build command from the web project directory, after package restore:

```powershell
dotnet publish -c Release --no-restore -o 'C:\Publish\InventoryControlSystem_Staging'
```

This is a manual deployment procedure, not an automated CI/CD pipeline.

## LDAPS authentication

### Certificate trust

The directory connection uses TLS through LDAPS on port `636`. The lab AD CS certificate infrastructure was configured, the relevant CA certificate was trusted on the application server, and the directory connection was tested with LDP. The application uses the directory server hostname and normal certificate validation. Certificate names, trust chains and expiry must be checked in each target environment.

### Authentication flow

```mermaid
sequenceDiagram
    participant U as User / browser
    participant W as ASP.NET Core application
    participant AD as Active Directory
    participant DB as SQL Server / ASP.NET Identity
    U->>W: Submit domain credentials
    W->>AD: LDAPS bind using user credentials
    AD-->>W: Authentication result
    W->>AD: Search user and direct group memberships
    AD-->>W: User attributes and memberOf
    W->>W: Resolve exactly one approved role
    W->>DB: Find or create local identity record
    W->>DB: Synchronize managed application roles
    DB-->>W: Identity and role data
    W-->>U: Application authentication cookie
    U->>W: Request protected controller action
    W->>W: Enforce role-based authorization
```

`ActiveDirectoryService.cs` reads the directory connection parameters from configuration, normalizes the submitted account name, builds a UPN, performs a Basic LDAP bind over TLS, and searches for the directory user by escaped `sAMAccountName`. It reads `displayName`, `userPrincipalName` and `memberOf` and returns an `AdUserInfo` object.

`Login.cshtml.cs` maps the returned group memberships to one approved application role, then uses ASP.NET Identity to find or create a local user without supplying the AD password to `CreateAsync`. It synchronizes the four managed roles and creates a sign-in cookie.

This is application-level form authentication against AD, **not** seamless browser Windows Integrated Authentication or Kerberos single sign-on. The browser-to-IIS link is HTTP in the current lab; LDAPS protects only the application-to-directory segment.

## Role-based access control

### AD-to-application role mapping

| AD security group | Application role | Intended use |
| --- | --- | --- |
| `GG_Inventory_Admins` | Admin | Full product management and category management. |
| `GG_Inventory_Managers` | Manager | Product viewing, creation and editing. |
| `GG_Inventory_Staff` | Staff | Product viewing. |
| `GG_Inventory_ReadOnly` | ReadOnly | Product viewing. |

The login handler rejects accounts that do not map to exactly one distinct approved role. Mapping is currently based on the common name of direct AD group memberships. Changes are synchronized at sign-in; existing sessions are not guaranteed to reflect directory changes immediately.

### Permission matrix

This matrix describes the implemented product-management controller rules, not a claim that every possible route in the original application has been audited.

| Operation | Admin | Manager | Staff | ReadOnly |
| --- | :---: | :---: | :---: | :---: |
| Product list / GetAll | Yes | Yes | Yes | Yes |
| Create product | Yes | Yes | No | No |
| Edit product | Yes | Yes | No | No |
| Delete product | Yes | No | No | No |
| Category management | Yes | No | No | No |

Staff and ReadOnly currently have identical product-management permissions; a separate staff stock-update workflow was not implemented. The management navigation is exposed to Admin and Manager only. Staff and ReadOnly may access authorized product-list routes directly; the existing customer-facing catalog is a separate surface.

### Server-side enforcement

The `ProductController` class requires an authenticated user. Individual actions additionally require appropriate roles. For example:

```csharp
[Authorize(Roles = SD.Role_Admin + "," + SD.Role_Manager)]
public IActionResult Upsert(int? id)
{
    // Existing product creation / editing logic
}
```

The POST Upsert action also requires Admin or Manager and uses anti-forgery validation. The Delete action requires Admin. The existing category controller remains Admin-only.

### Role-aware interface

The Razor product view exposes role-derived edit/delete flags to JavaScript. The navigation and product table render controls only for their intended roles. Hiding buttons is not the security boundary: authorization must be enforced by the controller.

**Admin — category management:** the captured session displays both Category and Product management navigation, and Create/Edit/Delete controls on the category list.

![Admin interface displaying category management controls](docs/screenshots/10-admin-interface.png)

**Manager — product management:** the captured session displays Product navigation and Create/Edit controls without Delete or Category management in the menu.

![Manager interface showing product editing without delete controls](docs/screenshots/11-manager-interface.png)

**Staff — product browsing:** the captured session shows the catalog and does not expose the Content Management menu.

![Staff product browsing interface without management navigation](docs/screenshots/12-staff-interface.png)

These three captures document the observed user interfaces and logged-in test sessions. They do not prove every prohibited HTTP operation was rejected. ReadOnly sign-in and explicit direct-route/API denial tests remain to be documented.

## Source code changes

The upstream solution was retained, with changes concentrated on infrastructure integration and application security behavior.

```text
Inventory-Control-System/
├── InventoryControlSystemWeb/             # ASP.NET Core MVC application
│   ├── Areas/Admin/Controllers/ProductController.cs
│   ├── Areas/Admin/Views/Product/Index.cshtml
│   ├── Areas/Identity/Pages/Account/Login.cshtml.cs
│   ├── Services/ActiveDirectoryService.cs  # New directory integration
│   ├── Views/Shared/_Layout.cshtml
│   ├── wwwroot/js/product.js
│   ├── appsettings.json                    # Sanitized configuration template
│   └── Program.cs
├── InventoryControlSystem.DataAccess/      # EF Core and repositories
├── InventoryControlSystem.Models/         # Application entities
├── InventoryControlSystem.Utility/        # Shared constants
├── docs/screenshots/                      # Redacted implementation evidence
├── .gitignore
├── LICENSE.txt
└── README.md
```

The tree highlights relevant files rather than listing every upstream file.

| Changed file | Purpose of modification |
| --- | --- |
| `Services/ActiveDirectoryService.cs` | Added LDAPS connection, bind, user lookup, group retrieval and filter escaping. |
| `Areas/Identity/Pages/Account/Login.cshtml.cs` | Added AD-first login, role mapping, local identity creation and role synchronization. |
| `Program.cs` | Configured persistent SQL Server access and registered the directory service through dependency injection. |
| `InventoryControlSystemWeb.csproj` | Added `System.DirectoryServices.Protocols` package. |
| `InventoryControlSystem.DataAccess.csproj` | Aligned EF Core and Identity EF packages to 8.0.28. |
| `InventoryControlSystem.Utility/SD.cs` | Added Manager, Staff and ReadOnly role constants. |
| `ProductController.cs` | Replaced a single class-wide Admin rule with authenticated access and action-specific role rules. |
| `Product/Index.cshtml` | Conditional Create button and role-derived JavaScript flags. |
| `wwwroot/js/product.js` | Conditional Edit/Delete controls in product rows. |
| `_Layout.cshtml` | Role-aware content management navigation. |
| `appsettings.json` | Added directory configuration and sanitized environment values for GitHub. |
| `.gitignore` | Excluded build output, backup files, local configuration, key files and new test product uploads. |

## Reproducing the environment

The repository contains application source and documentation, not virtual machine images, a live SQL backup, certificates, secrets or an automated infrastructure provisioning script. The steps below are a reproduction guide; environment-specific permissions, certificate setup and deployment details must be adapted and validated.

### 1. Prepare the directory server

Install AD DS and DNS, create a lab domain, configure static addressing and create the OUs, test accounts, four security groups and dedicated service accounts described above. Join the application and database servers to the domain after configuring their DNS to use the domain controller. Establish the LDAPS certificate and trust chain, then verify connectivity from the application server.

### 2. Prepare SQL Server

Install SQL Server 2025 Developer for a lab environment, configure the SQL engine service identity through SQL Server Configuration Manager, enable TCP/IP, configure the static SQL port and create a narrowly scoped inbound firewall rule. Create or restore the application database and apply the required existing migrations using an authorized migration identity. Do not grant schema-management permissions to the runtime service account just to make migrations work.

Example runtime access provisioning, to be performed by an authorized database administrator after replacing the placeholder with the actual service account:

```sql
USE [master];
GO
CREATE LOGIN [YOURDOMAIN\svc_iis_app] FROM WINDOWS;
GO
USE [InventoryControlSystem];
GO
CREATE USER [YOURDOMAIN\svc_iis_app] FOR LOGIN [YOURDOMAIN\svc_iis_app];
ALTER ROLE [db_datareader] ADD MEMBER [YOURDOMAIN\svc_iis_app];
ALTER ROLE [db_datawriter] ADD MEMBER [YOURDOMAIN\svc_iis_app];
GO
```

Run creation statements only if the login and user do not already exist. For production, use narrower permissions tailored to the application.

### 3. Configure the application

Clone the repository if you have access, then enter the web project directory:

```powershell
git clone https://github.com/amrtarekabdelhak2204-afk/Inventory-Control-System.git
cd Inventory-Control-System\InventoryControlSystemWeb
dotnet restore
```

The committed `appsettings.json` deliberately contains placeholders. Provide real values through an appropriate local or deployment configuration mechanism. The sanitized template uses strict SQL TLS settings and includes the directory domain as configuration rather than a hardcoded source value:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=YOUR_SQL_SERVER,1433;Database=InventoryControlSystem;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=30"
  },
  "ActiveDirectory": {
    "Server": "YOUR_DOMAIN_CONTROLLER",
    "Domain": "example.local",
    "Port": 636,
    "BaseDn": "DC=example,DC=local"
  }
}
```

Replace the example values with your directory and SQL configuration. Use a SQL server name matching its trusted certificate. The current repository template was sanitized after the live deployment; it is not a verbatim copy of the working lab's connection string. A fresh deployment of the sanitized copy has not been independently validated. Do not store credentials or certificate private keys in Git.

Check existing EF migrations if the `dotnet-ef` tool and packages are installed:

```powershell
dotnet ef migrations list
```

If schema changes need to be applied, back up the database first and run `dotnet ef database update` using an identity authorized to modify the schema. The runtime IIS service account should not be assumed to have that permission.

### 4. Publish and configure IIS

Install IIS and the ASP.NET Core 8 Hosting Bundle. Create the dedicated application pool and configure its identity securely. Grant the identity read/execute access to the deployed application and narrowly scoped write/modify access to the product-upload directory if required. Configure the website binding and appropriate firewall rule.

```powershell
dotnet build -c Release
dotnet publish -c Release --no-restore -o 'C:\Publish\InventoryControlSystem_Staging'
```

For updates to an existing website, use the backup/staging/stop-copy-start procedure described earlier. Preserve environment-specific settings and uploaded media. Do not deploy the sanitized template without replacing its placeholders. Avoid destructive directory mirroring over live uploaded data.

### 5. Validate sign-in and roles

Use lab accounts assigned to the appropriate AD groups. Test valid and invalid credentials, each approved role, an account without an approved group, and an account with conflicting group memberships. Confirm allowed actions succeed and denied operations fail on the server, not merely in the UI. Use HTTPS before entering real organizational credentials.

## Operational verification

### PowerShell health checks

Run the following on the relevant domain member or server, substituting actual hostnames as needed:

```powershell
# Domain member checks
Test-ComputerSecureChannel -Verbose
Get-NetConnectionProfile
Get-DnsClientServerAddress -AddressFamily IPv4

# Application server connectivity checks
Test-NetConnection YOUR_DOMAIN_CONTROLLER -Port 636
Test-NetConnection YOUR_SQL_SERVER -Port 1433

# SQL server checks
Get-Service MSSQLSERVER
Get-NetTCPConnection -LocalPort 1433 -State Listen

# IIS server checks (elevated PowerShell)
Import-Module WebAdministration
Get-Service W3SVC,WAS
Get-WebAppPoolState -Name 'InventoryControlSystemPool'
(Get-Website -Name 'InventoryControlSystem').PhysicalPath
```

To validate the actual worker-process owner after accessing the website:

```powershell
Get-CimInstance Win32_Process -Filter "Name='w3wp.exe'" |
    ForEach-Object {
        $owner = Invoke-CimMethod -InputObject $_ -MethodName GetOwner
        [PSCustomObject]@{
            PID = $_.ProcessId
            Account = "$($owner.Domain)\$($owner.User)"
        }
    }
```

On a server with multiple pools, correlate the PID with the intended pool using IIS tooling. A successful TCP probe proves transport reachability, not SQL authentication, TLS validation or application-level correctness.

### Observed results

| Validation item | Status / evidence |
| --- | --- |
| AD DS, DNS and Netlogon services | Observed running during earlier service checks. |
| SQL engine and TCP listener | Running; listening on IPv4 and IPv6 port 1433. |
| IIS pool and website | Started; deployed application displayed product and category data. |
| IIS runtime account | Actual worker process owner verified as the dedicated domain account. |
| SQL account configuration | Enabled Windows login and database read/write memberships confirmed. |
| LDAPS | Directory connectivity and bind tested during integration. |
| Admin and Manager | Login and role-aware UI observed; Manager create/edit previously tested. |
| Staff | Login and restricted navigation observed. |
| ReadOnly | Account and role configuration implemented; final login evidence pending. |
| Negative authorization tests | Direct protected-route/API denial evidence pending. |
| Domain trust incident | Repair returned True; SQL network profile later returned DomainAuthenticated. |
| SQL recovery | SSMS reconnected using explicit TCP address; application pages subsequently loaded. |
| Git publication | Initial push of `main` succeeded; local working tree reported clean at that point. |
| Backup and disaster recovery | File and database backups used during work; complete restore rehearsal not documented. |

## Troubleshooting and incident recovery

### 1. Broken domain secure channel and SQL connectivity

**Symptoms:** The application server resolved the SQL hostname to the correct internal IP, but the TCP connection to port 1433 failed. Ping also timed out. The SQL engine was Running, `netstat` and `Get-NetTCPConnection` showed port 1433 listening, and a local TCP probe succeeded.

**Diagnostic evidence:** The SQL server network profile was `Public` / `Unidentified network`, while its SQL inbound allow rule was limited to `Domain, Private`. `Test-ComputerSecureChannel` returned `False`. The SQL server could still discover the domain controller and connect to its LDAP port, so the issue was not simply absence of a network path to the DC.

**Recovery:** I repaired the secure channel on the affected SQL domain member using an authorized domain credential:

```powershell
Test-ComputerSecureChannel -Repair -Server 'YOUR_DOMAIN_CONTROLLER' `
    -Credential (Get-Credential) -Verbose
```

The repair returned `True`. Initial remote SQL connectivity still failed. After the subsequent recovery steps, including a SQL-server restart, the network profile was reported as `DomainAuthenticated` and SSMS successfully connected using the explicit SQL address and port. The existing Domain-profile firewall rule was left intact; disabling the firewall or permanently opening SQL on the Public profile was not required. Application pages for Admin, Manager and Staff were then observed working.

**Before recovery — SSMS connection error:**

![SSMS Named Pipes Provider error 40 and SQL Server error 2](docs/screenshots/13-ssms-connection-error.png)

**After recovery — SQL connection established:**

![SSMS connected to SQL Server after recovery, with internal connection details redacted](docs/screenshots/09-sql-recovered.png)

**Root-cause interpretation:** The broken trust and incorrect network classification were confirmed conditions consistent with the remote firewall behavior. The original cause of the trust break was not established. A final remote `Test-NetConnection` success output was not supplied, although the subsequent application screens demonstrate restored functionality. The SSMS `localhost` error was resolved by connecting explicitly to the SQL address/port; its precise local protocol failure was not isolated.

### 2. SQL pre-login handshake timeout

**Symptoms:** SQL transport was reachable in earlier testing, but the application experienced a pre-login TLS/SSL timeout (including connection-reset/timeout errors).

**Investigation:** Compared local and remote connections, checked TCP listeners, SQL logs and encryption settings, and examined connection behavior. TCP reachability alone did not guarantee successful SQL negotiation.

**Lab workaround:** Updated the connection string to use an explicit SQL endpoint, `Encrypt=False`, `TrustServerCertificate=True` and a 30-second connection timeout, then restarted the application. The connection worked afterward. Because multiple settings changed, the exact root cause was not isolated. This is not the recommended production configuration; the GitHub template instead requests encryption and certificate validation.

### 3. Offline package installation and dependency alignment

The application VM could not reach NuGet. I installed `System.DirectoryServices.Protocols` using a local offline package feed and aligned EF Core-related packages to 8.0.28. An attempted SqlClient update was not completed because of network restrictions. The final publish succeeded with existing compiler warnings and `NU1900` vulnerability-feed warnings; the latter means online package vulnerability data was unavailable, not that the dependencies were proven safe.

### 4. Domain time and networking configuration

During initial infrastructure setup, I corrected network adapter and DHCP/static-address conflicts and reviewed time zone and clock settings. Domain authentication relies on correct DNS and synchronized clocks; incorrect time can interfere with Kerberos authentication. The directory server's unnecessary second adapter was removed during setup to simplify network configuration.

### 5. Manager menu did not reflect the assigned role

The Manager role was assigned successfully but the navigation originally checked only the Admin role. I updated `_Layout.cshtml`, the product view and JavaScript controls to reflect Admin/Manager permissions, while protecting the underlying controller actions independently.

### 6. Source build and IIS deployment were different versions

Changes worked through the temporary Kestrel endpoint but were not reflected on the IIS website because the deployed files were a separate copy. I backed up the existing publication, generated a Release build in staging and deployed the updated files while preserving environment configuration and uploads. This eliminated the version mismatch.

### 7. File locking during build

An existing application process prevented replacement of output files, producing build-copy errors. Stopping the temporary application process before rebuilding resolved the lock. During IIS deployment, the affected application pool was stopped before copying updated binaries.

### 8. Missing product image after deployment

A product record existed in SQL Server, but its image was missing from the deployed static-files directory. The source-run and IIS environments had different `wwwroot` locations. I restored the required media to the IIS publication's product-image directory and reviewed the service account's required file permissions. The image reappeared. For a production system, persistent uploads should be managed independently of application releases and included in backup planning.

## Security considerations and limitations

The project is an operational learning environment, not a security-certified production system.

| Area | Recommended next step |
| --- | --- |
| Browser transport | Configure HTTPS on IIS before using real domain credentials; HTTP does not protect the login form or session in transit. |
| SQL TLS | Replace relaxed lab connection settings with a trusted SQL certificate and validated encrypted connection. |
| LDAPS | Maintain certificate trust and renewal; verify directory server names and never disable certificate validation. |
| Directory identity binding | Bind lookup results to the authenticated principal using stable identifiers; validate domain/UPN handling and match approved groups by full DN or SID instead of CN alone. |
| Local account linking | Review matching existing Identity users by UPN/email/account name to avoid unsafe account collisions; review legacy roles and registration/external-login paths. |
| Session security | Review lockout, MFA requirements, cookie security and revocation after AD group or account changes. |
| Authorization | Audit all controllers and endpoints, including direct API access and anti-forgery protection for destructive operations. |
| Service permissions | Scope database and filesystem access to required operations, review effective group memberships, and plan service credential rotation. |
| Availability | Add monitoring, documented recovery procedures and tested backups; consider redundancy if operational requirements demand it. |
| Dependency security | Run vulnerability checks when package feeds are reachable; resolve existing compiler warnings and review inherited packages. |
| Publication | Preserve the upstream license and keep repository access restricted until organizational permission and a thorough sensitive-data review are complete. |

The current group lookup reads direct `memberOf` values rather than recursively expanding nested groups. The login handler synchronizes its four managed roles but does not automatically remove unrelated legacy roles. These design choices must be reviewed before broader deployment. The screenshots in this document are selectively redacted lab evidence, not a complete security audit. They do not contain real passwords or private keys; review them and the entire Git history before any external publication.

## Lessons learned

- Infrastructure services are interdependent: a domain trust failure can affect network classification, firewall behavior and database reachability even while SQL is listening locally.
- DNS resolution, TCP connectivity, TLS negotiation, identity authentication and application authorization are different layers and should be tested independently.
- The account that starts a web application determines the operating-system identity used for integrated database access.
- Source builds and deployed IIS files are separate artifacts; staging and deliberate configuration management prevent version drift.
- Role-based UI behavior improves usability, but server-side rules provide actual enforcement.
- Uploaded media and environment-specific configuration must survive application updates.
- Documentation should distinguish observed results from intended permissions, workarounds from root-cause fixes, and lab readiness from production readiness.

## Credits and license

This repository is derived from the original [InventoryControlSystem_MVC](https://github.com/maherhms/InventoryControlSystem_MVC) project. The original application, its upstream development history and existing assets remain attributable to their respective authors. My contribution consists of the Windows infrastructure setup, IIS and SQL integration, AD/LDAPS authentication, role-based access modifications, deployment, troubleshooting and documentation described above.

The upstream `LICENSE.txt` declares the MIT License and is retained in the repository. Its original copyright line contains placeholders; do not replace it with an invented copyright attribution. Preserve upstream notices and applicable third-party licenses, and obtain any required organizational approval before making the repository public.

---

**Portfolio focus:** Windows Server Administration · Active Directory · DNS · IIS · SQL Server · PowerShell · LDAPS · ASP.NET Core Identity · RBAC · Manual Deployment · Troubleshooting
