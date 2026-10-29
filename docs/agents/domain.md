# Domain documentation

IGMS uses a single-context documentation layout:

- `GLOSSARY.md` at the repository root for agreed domain terms.
- `docs/adr/` for architectural decisions that are costly to reverse, surprising without context, and represent a real trade-off.

Before exploring an affected area, read the glossary and relevant ADRs if they exist. Continue if they are absent. Create entries only when terms or decisions are resolved; use `domain-modeling` for that work.

Use glossary terms consistently in specs, tickets and test descriptions. Keep implementation details and temporary plans outside the glossary. Surface conflicts with an ADR before changing the design.

Separate current code behavior, documented intent and user-approved policy. A README updated with code is a useful requirement candidate, not independent proof that every business decision is agreed.

Check Git visibility when adding domain docs: `docs/adr/` remains local under the current ignore policy. Add narrow sharing exceptions for selected approved ADRs when needed.
