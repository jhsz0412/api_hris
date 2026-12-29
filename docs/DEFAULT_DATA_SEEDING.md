# Default data seeding

A full setup run seeds the client organization chart: three companies, their departments, positions, employees, reporting lines and one login for every employee. `--reference-only` runs skip this step.

The seeder lives in [OrganizationDefaultDataSeeder.cs](../src/Modules/Organization/Organization.Infrastructure/Persistence/OrganizationDefaultDataSeeder.cs) and [DefaultUserAccountSeeder.cs](../src/Modules/Identity/Identity.Infrastructure/Persistence/DefaultUserAccountSeeder.cs). Both run from the [setup console](../src/HrisSys.DatabaseSetup/Program.cs) after the minimal `DEFAULT` company seed. The system owner keeps the separate `ADMINISTRATOR` account in the `DEFAULT` company. These three companies are the client data.

## Rules

- Seeding is additive and idempotent. Record IDs come from a stable key hash, so a rerun finds the same rows. No record is deleted or overwritten.
- A company that already has at least one employee is left untouched, including its structure and accounts. This protects a database whose companies were configured by hand.
- An existing username is never modified, and its password is never reset.
- Every seeded employee gets one account. The default password for all seeded accounts is `Hris@123!!Hris`.
- Each account has an active membership in its own company, linked to its employee record, and the company-scoped `Employee` role. The role grants self-service permissions only: leave applications and balances, own schedule and schedule changes, own documents, own onboarding and offboarding, own interview and opportunity lists, employee-relations notices, and the approval inbox.
- `Hris@123!!Hris` has 14 characters, so it meets the interactive password minimum of 12 characters. The seeder hashes it with the same hasher used for sign-in, so login works.
- The administrator account also receives a membership in each seeded company so it can switch companies. Its role remains company-scoped to `DEFAULT`; group oversight supplies read and manage access.

## Main Company (`MAIN`)

| Employee number | Name | Position | Department | Reports to |
| --- | --- | --- | --- | --- |
| MAIN-001 | Victor Sy | Managing Director | Executive & Administration | - |
| MAIN-002 | Hannah Del Rosario | Executive Assistant | Executive & Administration | Victor Sy |
| MAIN-003 | Jerome Rivera | Admin Officer | Executive & Administration | Victor Sy |
| MAIN-004 | Elena Ramos | HR Manager | Human Resources | Victor Sy |
| MAIN-005 | Marco Villanueva | HR Admin | Human Resources | Elena Ramos |
| MAIN-006 | Sophia Mendoza | HR Associate | Human Resources | Marco Villanueva |
| MAIN-007 | Kevin Bautista | HR Associate | Human Resources | Marco Villanueva |
| MAIN-008 | Clarisse Aquino | HR Associate (probationary) | Human Resources | Marco Villanueva |
| MAIN-009 | Daniel Soriano | Sales & Marketing Manager | Sales & Marketing | Victor Sy |
| MAIN-010 | Gabriel Reyes | Production Lead | Sales & Marketing | Daniel Soriano |
| MAIN-011 | Alyssa Navarro | Marketing Specialist | Sales & Marketing | Daniel Soriano |
| MAIN-012 | Joshua Mercado | Marketing Specialist | Sales & Marketing | Daniel Soriano |
| MAIN-013 | Patricia Lim | Marketing Specialist (probationary) | Sales & Marketing | Daniel Soriano |
| MAIN-014 | Roberto Tan | Finance Manager | Finance & Accounting | Victor Sy |
| MAIN-015 | Camille Santos | Payroll Specialist | Finance & Accounting | Roberto Tan |
| MAIN-016 | Rafael Cruz | Accounting Associate | Finance & Accounting | Roberto Tan |
| MAIN-017 | Nicole Garcia | Accounting Associate | Finance & Accounting | Roberto Tan |
| MAIN-018 | Kenneth Torres | IT Manager | Information Technology | Victor Sy |
| MAIN-019 | Adrian Castillo | System Administrator | Information Technology | Kenneth Torres |
| MAIN-020 | Bianca Flores | IT Support Specialist | Information Technology | Kenneth Torres |

## Company 1 (`COMPANY1`)

| Employee number | Name | Position | Department | Reports to |
| --- | --- | --- | --- | --- |
| CMP1-001 | Miguel Fernandez | Operations Manager | Operations | - |
| CMP1-002 | Dennis Ocampo | Warehouse Supervisor | Operations | Miguel Fernandez |
| CMP1-003 | Carlo Diaz | Logistics Coordinator | Operations | Dennis Ocampo |
| CMP1-004 | Ryan Pascual | Logistics Coordinator | Operations | Dennis Ocampo |
| CMP1-005 | Christian Gomez | Logistics Coordinator (probationary) | Operations | Dennis Ocampo |
| CMP1-006 | Michelle Ong | Branch Manager | Store Sales | Miguel Fernandez |
| CMP1-007 | Katrina Velasco | Sales Associate | Store Sales | Michelle Ong |
| CMP1-008 | Paolo Enriquez | Sales Associate | Store Sales | Michelle Ong |
| CMP1-009 | Dianne Tolentino | Sales Associate (probationary) | Store Sales | Michelle Ong |
| CMP1-010 | Christine Chua | Branch Accountant | Finance & Admin | Miguel Fernandez |
| CMP1-011 | Leah Manalo | Admin Assistant | Finance & Admin | Christine Chua |

## Company 2 (`COMPANY2`)

| Employee number | Name | Position | Department | Reports to |
| --- | --- | --- | --- | --- |
| CMP2-001 | Anthony Morales | Operations Manager | Operations & Field Services | - |
| CMP2-002 | Mark Anthony Ramos | Dispatch Lead | Operations & Field Services | Anthony Morales |
| CMP2-003 | Bryan Lopez | Field Technician | Operations & Field Services | Mark Anthony Ramos |
| CMP2-004 | Justine Aguilar | Field Technician | Operations & Field Services | Mark Anthony Ramos |
| CMP2-005 | Noel Padilla | Field Technician (probationary) | Operations & Field Services | Mark Anthony Ramos |
| CMP2-006 | Grace Valdez | Account Manager | Client Relations & Sales | Anthony Morales |
| CMP2-007 | Samantha Cruz | Account Executive | Client Relations & Sales | Grace Valdez |
| CMP2-008 | Ivan De Leon | Account Executive (probationary) | Client Relations & Sales | Grace Valdez |
| CMP2-009 | Rosemarie Dizon | Billing Officer | Finance & Support | Anthony Morales |
| CMP2-010 | Erika Salazar | HR / Timekeeping Coordinator | Finance & Support | Anthony Morales |

## Accounts

Usernames follow `first.last` and the email follows `username@<company domain>`. All seeded accounts use password `Hris@123!!Hris`.

- `MAIN` accounts: `victor.sy`, `hannah.delrosario`, `jerome.rivera`, `elena.ramos`, `marco.villanueva`, `sophia.mendoza`, `kevin.bautista`, `clarisse.aquino`, `daniel.soriano`, `gabriel.reyes`, `alyssa.navarro`, `joshua.mercado`, `patricia.lim`, `roberto.tan`, `camille.santos`, `rafael.cruz`, `nicole.garcia`, `kenneth.torres`, `adrian.castillo`, `bianca.flores`. Domain: `maincompany.com.ph`.
- `COMPANY1` accounts: `miguel.fernandez`, `dennis.ocampo`, `carlo.diaz`, `ryan.pascual`, `christian.gomez`, `michelle.ong`, `katrina.velasco`, `paolo.enriquez`, `dianne.tolentino`, `christine.chua`, `leah.manalo`. Domain: `company1.com.ph`.
- `COMPANY2` accounts: `anthony.morales`, `mark.ramos`, `bryan.lopez`, `justine.aguilar`, `noel.padilla`, `grace.valdez`, `samantha.cruz`, `ivan.deleon`, `rosemarie.dizon`, `erika.salazar`. Domain: `company2.com.ph`.

Each company also receives its own employment types, employment statuses, one `Head Office` work location and the standard separation reasons, because those reference rows are company-owned.

## Related data

The seed also runs the existing per-company reference seeders for the new companies: contract types and movement types, employee-relations references, recruitment defaults, onboarding templates and offboarding templates. Department heads are set on every seeded department.

## Verification

After setup, sign in as `elena.ramos` with `Hris@123!!Hris`, select Main Company and open **Employees**. The organization chart must show 20 employees for Main Company, 11 for Company 1 and 10 for Company 2. Rerun setup and confirm the counts do not change.
