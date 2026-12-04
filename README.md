# CPLATFORM (FinHub and CFO Toolkit)

**FinHub** is the Defence Finance Group landing page for the CAPS Platform (CPLATFORM). Staff use it to open the card administration, compliance and finance tools available in their environment. Some tools run inside the CPLATFORM Web Site. Others, including CAPS Core, CAPS Portal and the CAPS Compliance Register, open on their own sites and check access there.

## Landing pages

Defence opens `Default.aspx` for FinHub. WARATAH opens `CFO-Toolkit.aspx` by default. The two pages have their own tile layout and read the site's configured destinations. To check the Defence landing page on WARATAH, open `Default.aspx` explicitly under the CPLATFORM application.

## What staff can open in FinHub

The four CAPS tiles appear first when their destinations are configured.

| Tile | Used for | Tile key |
| --- | --- | --- |
| CAPS Core | Administer cards, applications and cardholder records. | `CAPS` |
| CAPS Data Explorer | Filter published card and application datasets, preview matching records and export to Excel. Hosted with the CAPS Core reports. | `CAPSDataExplorer` |
| CAPS Portal (DCCP) | Apply for a card and request changes to an existing card. | `DCCP` |
| CAPS Compliance Register (FNCP) | Lodge, review and track financial non-compliance incidents. | `FNCP` |

FinHub also supports the following finance tools. Availability depends on the local tile settings.

| Area | Tools |
| --- | --- |
| Accounts and journals | Chart of Accounts Search, eJET and eJET Multi |
| Purchasing and payments | LPPI Review Dashboard, POD (PO Review Dashboard, tile key `PORD`) and Prepayments Control Centre |
| Reporting and workflow | NORM financial statements, NORM Control Centre and DFG Forms |

## How the landing page works

`Default.aspx` defines each tile's order, title, description and inline icon. Its code-behind, `Default.aspx.cs`, reads the current site's settings and renders the configured links. The four CAPS tiles open in a new tab. The two buttons above the grid have separate `CPlatform.HeroCta.Primary.*` and `CPlatform.HeroCta.Ghost.*` settings.

| Setting in `web.config` | Behaviour |
| --- | --- |
| `CPlatform.Environment` | FinHub displays DEV, UAT or PROD. If the setting is empty, it checks the `CPLATFORM_ENV` environment variable. An unrecognised or unresolved value displays UNKNOWN. |
| `CPlatform.Tile.<key>.Url` | The destination for this installation. A missing or blank value hides the tile. A relative URL resolves at FinHub. Use the full URL for a separately hosted application. |
| `CPlatform.Tile.<key>.Environments` | Optional comma-separated list matched against the displayed environment. A blank or missing list makes a configured tile visible in every environment. |

To add a launcher, follow an existing tile in `Default.aspx`, choose a unique key and merge its settings into the target site's existing `<appSettings>`. To withdraw a launcher, clear its URL. Each destination enforces its own access rules. For example, the Explorer checks the signed-in Windows account against CAPS Card Administration access on every preview and export.

## Application layout

| Location in the full project | Purpose |
| --- | --- |
| `Default.aspx`, `Default.aspx.cs`, `web.config` | Landing page, tile visibility, environment indicator and site configuration |
| `CFO-Toolkit.aspx`, `CFO-Toolkit.aspx.cs`, `css/cfo-toolkit.css` | WARATAH's CFO Toolkit page, its helpers and its styles |
| `LPPI/`, `PORD/`, `NORM/`, `Prepayment/`, `eJET/` | Finance module pages. Each module owns its workflows and outputs. |
| `App_Code/` | Shared or module-specific C# helpers, imports, exports and base pages |
| `Database/`, `sql/` | Site-managed OLE DB data links and versioned database scripts |
| `css/`, `js/`, `images/`, `bin/` | Styles, client behaviour, images and runtime assemblies |
| `reference/` | Engineering reference files used to verify output formats |

CPLATFORM is an ASP.NET Web Forms Web Site on .NET Framework 4.8, using C#, SQL Server, plain CSS and JavaScript. ASP.NET compiles page code and `App_Code` on the server. Keep shared code compatible with the site's C# compiler. The Excel modules use EPPlus.

## Configuration and release

- Maintain the installed `web.config` separately on WARATAH, client UAT and client PROD. Merge the specific keys for a change. Retain each site's environment, addresses, authentication settings, data links and mail settings. A change to `web.config` or `App_Code` can restart the ASP.NET application.
- The client UAT configuration declares anonymous authentication disabled. On client PROD that IIS section is locked at server level. Adding UAT's declaration to PROD can produce HTTP 500.19.
- For a cross-site link, use a working operator-facing URL from the same environment. For the Explorer, use the CAPS Core `SelfServiceReports/DataBrowser.aspx` page. The report uses the existing CAPS connection, Windows sign-on and CAPS user tables. Its database objects, audit and catalogue belong with the report.
- Check the FinHub environment indicator, open each changed tile and confirm the destination environment and expected access. Clear the affected tile URL if its destination is unavailable.

### Shared development and WARATAH publishing

Start a feature branch from the latest `origin/uat` and open a pull request back to `uat`. The **WARATAH validation** check compiles and packages the application. Once it passes, merging into `uat` triggers **Deploy WARATAH**. Check the deployment result after merge. If an existing branch predates the workflows, integrate the current `origin/uat` before publishing.

The deployment preserves the installed configuration, UDLs, uploads and evidence. Merge tile settings into the installed WARATAH `web.config` when enabling a destination. IIS default-document order selects the home page. [WARATAH deployment and rollback](docs/WARATAH_DEPLOYMENT.md) · [Repository instructions](AGENTS.md)

## Working on a finance module

Start with the module's in-app Help where provided, including `LPPI/LPPI_Help.aspx`, `PORD/PORD_Help.aspx` and `NORM/NORM_Help.aspx`. Check its base page, helper and SQL scripts before changing access or data handling. For OLE DB commands, parameter order matters. Keep query aliases aligned with the `Eval()` bindings in the markup. Use Australian spelling and the site's existing styles.

### LPPI Review maintainer notes

LPPI Review loads a BODS late-payment extract, issues review packages by Capability Manager Program, collects payable decisions and exports approved interest payments to ERP under the Supplier Pay On-Time or Pay Interest Policy. The in-app Help covers the workflow, recipient configuration, review deadlines, reminders and troubleshooting. [Policy reference (RMG 417)](https://www.finance.gov.au/publications/resource-management-guides/supplier-pay-time-or-pay-interest-policy-rmg-417)

- **Files and decisions.** `LATEPMT_INTEREST_REVIEW_*.xls` extracts are tab-delimited UTF-8 text. `tblLPPI_*` holds source lines, packages, reviews and history. A decision is stored against the smallest DocumentID for an accounting document and shared across its lines. Packages group by CM Program. The document's own Capability Manager provides its charge cost centre.
- **Access and email.** LPPI admin pages use the module's admin gate. Individual POC tokens cover that recipient's documents. The AS Fin package token covers the package, and the POC list is fixed once it leaves NotSent. Verify `LPPI.ProductionMode`, `LPPI.BaseUrl`, SMTP, sender, support mailbox and the SAP Fiori host at cutover. UAT uses the test send state. PROD sends real email. Retain inline font declarations on text in email templates for desktop Outlook.
- **ERP export.** Compare output against the original Payment Request bulk-upload template under `reference/`. Keep the original file as issued. ERP expects the worksheet `SAPUI5 Export`, the original headers and all 27 cells in every data row, including empty cells. The workbook must contain `docProps/core.xml` and `docProps/app.xml`. Preserve the dense-cell fill and the workbook property assignments in `LPPIExport`. The exported tax code is `P5`.
