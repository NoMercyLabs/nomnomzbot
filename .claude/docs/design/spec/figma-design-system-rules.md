# NomNomzBot — Reading Figma Input

> **Reference note, not a spec.** Figma is non-canonical (`frontend-design-system.md` DS1). The old Figma
> file is discarded; a fresh one may be minted from the spec later. The shadcn/ui (new-york) design system
> ported to the Vue dashboard (`dashboard/`) is the single source of truth: tokens, components and variants
> live in `frontend-design-system.md` and `frontend-design-system.catalogue.md`.

When a Figma frame is given as a reference:

1. Find the route that owns the screen in `frontend-vue-page-map.md`.
2. Read the domain spec and `frontend-ia.md`: the data shown, the actions offered, the permission floor.
3. Check the typed API client (`dashboard/src/api/`) for the endpoints and DTOs that exist.
4. Map every Figma color, radius, spacing and type size to the nearest design-system token. Figma values are a direction; tokens are the law. Never copy a Figma hex or px value.
5. Gate writes by permission and route destructive actions through the shared confirm dialog.
6. Put all visible text in the i18n files, never in the template.
7. Load the `sleak` skill first: one primary action per group, concentric radius, scarce accent.
