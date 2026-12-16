# NORM accounting UX register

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
