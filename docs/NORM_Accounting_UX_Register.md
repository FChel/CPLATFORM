# NORM accounting UX register

## Current disposition · AR07 · private DEV

Maintain this section as requirements change. The historical text below preserves original wording and decisions. IDs are local to each source. Delivered records implementation within the stated scope. Only explicit acceptance evidence supports Owner accepted.

### Current business testing

| ID | Requirement | Status | Evidence and related items |
|---|---|---|---|
| UX-01 | Reduce diagnostic clutter | Delivered | Four statements and supporting notes. Source help and equity reconciliation expand in place. DRL-03, UI-01. |
| UX-02 | Journal entry presentation | Delivered | Both journal editors retain totals, aligned amounts, validation and save feedback. UI-04, U08–09. |
| UX-03 | Actionable reconciliation items | Delivered | Period and amount, separate causes and short controls for statement lines, mapping, trace and review. NAV-03, DRL-07. |
| UX-04 | Materiality and reporting precision | Delivered | Annual cash and equity evidence and explicit judgement. REF-01, DRL-01. |
| UX-05 | Assurance results grouping | Delivered | Three counted groups and links to evidence and review. November UX-06, UI-02. |

### November · Stage 3 Increment 4 and subsequent deferrals

Sources are the 28 November UAT closeout, 29 November PR36 Owner acceptance and BRD v0.7 Current Requirements Traceability and Gap Register. The Increment 6 Owner decision repeats four exclusions. No separate numbered I6-UX-01, I6-UX-02, I6-UX-03 or I6-UX-04 register was located in the project records, retained packages or repository history. Their provenance is outstanding. No guessed correspondence or acceptance has been assigned.

| ID | Original description | Status | Related evidence |
|---|---|---|---|
| UX-01 | Generic save confirmation does not distinguish incomplete, failed or reconciled schedules. | Owner accepted | PR36 · journal feedback is separate |
| UX-02 | Change reason label does not explain initial comparative entry requirements. | Owner accepted | PR36 · comparative entry |
| UX-03 | Missing-amount messages remain stale following rejected saves. | Owner accepted | PR36 · manual schedules |
| UX-04 | Direct navigation between notes. | Delivered | NAV-03/04 · reconciliation note selector |
| UX-05 | Draft Note 5.1 totals should follow the current and non-current components. | Owner accepted | PR36 · Note 5.1 |
| UX-06 | The assurance interface is difficult to navigate. | Delivered | UI-02 · Assurance interface navigation and readability, including automated reconciliation results and supporting evidence. |
| UX-07 | Outstanding disclosure checks are absent alongside the manual draft schedules. | Owner accepted | PR36 · disclosure evidence |
| UX-08 | Misleading **Unsupported in NORM** descriptions and potentially legacy-only manual disclosure input validation. | Owner accepted | PR36 · descriptions |
| UX-09 | Buttons have clearly visible labels and distinguishable appearance without mouse hover. | Partially implemented | NAV-05 · accounting actions visible, wider review deferred |
| UX-10 | Present user-facing timestamps in Canberra time with automatic AEST and AEDT handling, Australian date formatting and a consistent 24-hour clock. Retain UTC in underlying database and audit records. | Partially implemented | NAV-06 · reference and review timestamps, wider review deferred |

### Reconciliation and AR05 status index

Original descriptions are retained below. AR05 was recovered as grouped rows in the December accounting register. Grouped U and P identifiers share their recorded description. Separate original issue narratives were unavailable.

| IDs | Status | Scope, duplicates and remaining work |
|---|---|---|
| NAV-01, NAV-05, UI-01, UI-05 | Partially implemented | Consistent accounting navigation and visible actions. Defer wider wording and styling across administration and unrelated modules to a dedicated interface review. |
| NAV-02, NAV-03, NAV-04, U10, P05 | Delivered | Selected configuration, period pair, supporting note and return navigation. Scroll recovery is best effort after a changed document. Suppliers previously accepted only for its original scope. |
| NAV-06 | Partially implemented | November UX-10. Canberra time on reference and review evidence. Defer unrelated timestamp changes until each source's time zone is verified. |
| NAV-07, DRL-06, U01, P06 | Delivered | Scoped restrictions and editable mapping workbook with underlying accounts. |
| NAV-08 | Deferred | Compact import and setup preview requires separate work on those workflows. |
| DRL-01, DRL-04, DRL-05, DRL-07, DRL-08, U02, U03, P08 | Delivered | Cents, classification, zero contributors, retained metadata and mapping independent of imported rows. |
| DRL-02, U04 | Delivered | One-unit difference shortcut on eligible note details, explicit replacement and removal. |
| DRL-03, UI-02, UI-03, P01, P02, P03, P07, REF-01 | Delivered | Grouping, accounting presentation and incomplete versus unreferenced calculations. |
| UI-04, U08, U09, P09 | Delivered | Accounting and separate cash-flow effects, recalculation and save confirmation. |
| REF-02, U05, U06, U07, P04 | Delivered | Structured preview and versioned corrections. Full document extraction deferred as a separate import project. |
| REF-03 | Delivered | Owner adoption of validated comparative cash, with disclosure review retained. |
| ADM-01 | Partially implemented | Administrative entry and entity grants. External identity and archive isolation remain operational responsibilities. |
| ADM-02 | Deferred | Entity maintenance, manual tables, finer access and statutory publication exceed this interface correction. |

### Judgement and control evidence

A preparer can qualify a failed annual cash or equity check only when its published total agrees with the presentation, the calculation is available and every relevant residual is strictly below one A$000 unit and any lower configured materiality. Inspect the whole judgement, including qualitative factors and aggregate effects. The Owner chose this ceiling for eligibility only. A zero-sum adopted opening reclassification is shown alongside the remaining component differences. Missing inputs, unclassified movements, unbalanced journals and presentation failures remain subject to their original controls.

The audit event retains the run, original amounts, identity and reason. New runs or changed reference versions require fresh judgement. Approval evidence includes the applicable decisions. Acknowledgement leaves the original checks, trial balance, journals, reported figures and approval responsibilities intact.

### Private DEV verification · AR07

Edge compared 87 statement rows on DOOR-2025 run 205 with the pre-change snapshot. Both FY2025 judgements were available. The FY2024 precision limitation remained visible. NIHRACS run 135 opened with its genuine cash and equity findings.

The isolated copy started with the same rows. Both reasoned decisions on run 207 survived reload and appeared in review evidence. Cash reconciliation and equity ceased to block the pack. Disclosure and comparative cash obligations remained. An accounting journal edit required fresh decisions. A copied cash journal saved and recalculated. A synthetic note reference enabled the double-click rounding exercise. A one-unit presentation mismatch on run 213 prevented equity acknowledgement. Removal restored the original adjustment state. Mapping workbook export contained 429 first-sheet rows including headers.

## Historical record

This register records the Owner's Reconciliation 03 identifiers alongside earlier evidence. The maintained NORM BRD assessment, Increment 6 readiness and existing review packages retain their original decisions and evidence. Statuses below apply to the scope described in each row.

| ID | Requirement | Disposition |
|---|---|---|
| NAV-01 | Consistent navigation terms | Uses the established face, note, Mapping and calculation terms in reconciliation. Wider terminology review deferred. |
| NAV-02 | Preserve reporting context | Reconciliation 01 introduced the scoped draft and period pair. Note and edit routes retain or refresh that context through recalculation. |
| NAV-03 | Navigate statements, notes, narratives and assurance | Reconciliation 02 delivered the first statement-to-note route. Reconciliation 03 extends note routing. Narrative and assurance navigation retain their prior workflows. |
| NAV-04 | Active supporting-note references | Suppliers accepted in Reconciliation 02. Reconciliation 03 adds the identified income statement note routes and a companion contract-liability view. |
| NAV-05 | Visible action and save controls | Accounting edit actions are visible inside their expanded sections. Broader controls deferred. |
| NAV-06 | Australian dates and Canberra local time | Existing Australian statement date and controlled Canberra deployment window retained. Wider date-format changes deferred. |
| NAV-07 | Meaningful restrictions | Existing preparer, draft and controlled-output restrictions retained. Business input checks explain the corrections required for accounting forms. |
| NAV-08 | Compact TB and configuration previews | Deferred. Existing previews and their evidence remain in the project records. |
| DRL-01 | Format underlying amounts in dollars and cents | Implemented for supporting-note drill-down. |
| DRL-02 | Explain rounding in dollars and cents | Natural rounding and manual presentation amounts shown separately when applicable. |
| DRL-03 | Reduce technical metadata in default view | Technical lineage is available in a collapsed section. |
| DRL-04 | Show account code, description and mappings | Frozen reporting and cash-flow codes are visible in the accounting table. |
| DRL-05 | Expand zero-value accounts | Collapsed zero contribution section distinguishes working mappings from retained rows. |
| DRL-06 | Expand unmapped accounts | Collapsed list uses the selected retained calculation period. |
| DRL-07 | Direct account mapping | Uses the shared mapping persistence and draft authorisation. The editor distinguishes frozen and working classifications. |
| DRL-08 | Retain underlying metadata | Source trace, mapping ID and fingerprints are available under Technical details. |
| UI-01 | Reduce prominence of administration and audit | Reconciliation 01 simplified the accounting view. Reconciliation 03 condenses technical trace metadata. Wider administrative layout deferred. |
| UI-02 | Assurance layout and readability | Deferred. Existing assurance workflows and findings retain their previous status. |
| UI-03 | Recognisable financial presentation | Reconciliation 01 and 02 established the face and Suppliers note formats. Other applicable supporting comparisons reuse the same presentation. |
| UI-04 | Prioritise draft preparation | Rounding, journal and mapping actions are available to the existing scoped preparer. Existing approval roles remain in force. |
| UI-05 | Consistent overall styling | Accounting work reuses existing NORM tables and controls. Wider styling work deferred. |

Sources include the NORM BRD Compliance Assessment of 6 December 2026, the Increment 6 readiness record and the retained Accounting Reconciliation 01 and 02 review packages. The consulted local records did not contain an earlier register with these identifiers.

## Accounting Reconciliation 04 · Owner findings, 16 December 2026

These entries update the earlier dispositions for NIHRACS FY2026 Departmental drafts. Local verification covers synthetic draft calculations. Owner confirmation on the deployed data remains open.

| ID | Owner finding | AR04 disposition |
|---|---|---|
| NAV-02 | Run 51 silently changed to Employee Pilot 28. | Workspace selector shows entity, year, stream, version, status and run. Explicit links retain the selected run and mapping release. Stale runs require reselection. |
| NAV-03 / NAV-04 | Income comparison stopped at one statement. | Four linked comparisons and an exception list include supporting lines even when differences cancel. The two uses of 2.2A open separately. |
| REF-01 | Green cash indicators gave false assurance. | Compare presented amounts separately for both years. Placement follows each amount. Highlight differences, flag incomplete calculations and show missing results. |
| REF-02 | Reference origin and corrections were obscure. | External references and history shows sourced versions by release and period. Administrators record amendments in a new version. Keep calculation and reference independent. |
| DRL-01 / DRL-04 / DRL-07 | Cash failure lacked a route to correction. | Trace the exact difference, opening and closing cash, activity and GLs. Allow cash classification changes while retaining financial mapping. |
| DRL-03 / UI-01 / UI-03 | ERP label, monetary messages and excessive technical detail. | Identify the selected trial balance, group dollar figures, use explicit zeroes, collapse technical detail and show both periods together. |
| UI-04 | Journal descriptions too small. | Use a resizable three-line field with the existing 240-character limit. Existing accounting actions recalculate the draft. |

NAV-01, NAV-05 through NAV-08, UI-02, wider styling, other modules, controlled output and unrelated remaining items retain their earlier scope and dispositions. The Owner resolves accounting differences. No entry records acceptance of deployment.

## Independent preparer exercise

| Area | Status |
|---|---|
| Annual context | One approved company, ledger and stream per agency and year. Rollover links the prior approval. Check live navigation before handover. |
| Comparisons | Current external answers optional. Approved prior runs and original budgets have separate sources. Missing and incomplete comparisons cannot certify agreement. |
| Access | Windows and NORM roles retained. Entity and reporting grants need database support. Year and release restrictions are unavailable. Confirm external isolation separately. |
| Establishment | Initial PRIMA inventory, equity configuration, new table definitions and statutory publication still need support outside the annual draft screens. |

## AR05 · Accounting completion · 16 December 2026

This update supersedes the earlier dispositions for the annual workflow. Local verification and Owner acceptance are separate.

| Existing or new ID | Scope and disposition |
|---|---|
| NAV-02 / NAV-03 | U10, P05. Retain run and note on recalculation and follow the active reporting context into setup. Scroll restoration is best effort. |
| NAV-07 / DRL-06 | U01, P06. Editable workbook includes accepted current and prior balances, mapped and unmapped accounts. Filter blank classifications. Wrong configuration names are restricted to authorised entities. |
| DRL-04 / DRL-05 / DRL-07 | F02, U02–03, P08. Independent financial and cash allocation, both years, N/A and collapsed zero movements. |
| DRL-02 | F06, U04. Replace within ±1 A$000, remove or double-click eligible Difference. Review existing exceptions. |
| REF-01 / UI-03 | F03, F05, F07, P01–03. Partial activity and missing openings, nil versus missing results, hierarchy totals and independent detail differences. |
| REF-02 / DRL-03 | U05–07, P04. Structured Excel preview, unmatched rows, versioned individual changes and grouped history. Existing document scans remain separate. Full publication extraction deferred. |
| REF-03 | F04. Named Owner adoption, source, hierarchy arithmetic and closing cash check, review snapshot, current-year reconciliation. |
| UI-04 / DRL-01 | F01, U08–09, P09. Draft journal entry in dollars and cents. Cash effects separate from general ledger adjustments. |
| UI-01 | P07. Agency and year in annual configuration summaries. Keep original source and authority wording in evidence. |
| ADM-01 | A01, A03, A04. Administrator entry point, entity preparation and stream grants. Windows identities and external archive isolation remain operational responsibilities. |
| ADM-02 | Deferred entity, company, ledger and PRIMA maintenance, new manual table designs, finer year restrictions and statutory publication. |
