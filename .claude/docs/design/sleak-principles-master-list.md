# Sleak master list: principles of good UI and UX

This is the master list for growing Sleak into a complete design guidance skill.
It merges three inputs: the current Sleak rules, the five-states video principles, and 504 researched principles.
A critic pass then added 59 principles, fixed 8 entries and merged duplicates.
Duplicates are merged. The most concrete rule is kept. All sources are kept (see Sources at the end).
Vague items with no checkable rule are dropped.
Retired ids: G28 (now in P12), H13 (now in F10), Q24 (now in V9) and Q25 (now in V7). These ids are not reused.
Three merges keep one home per rule: Back behavior is in I5 (was also in Q12), format rules are in P11 (was also in N16), and the destructive-default rule is in F11 (F17 and K11 point to it).
New parts W (Live streaming and overlays), X (AI features) and Y (Sound and haptics) hold the critic's new areas.
WCAG levels: A for 1.2.2, 1.4.1, 1.4.2, 2.1.2, 2.1.4, 2.2.1, 2.2.2, 2.3.1, 2.4.3, 2.5.1, 2.5.2, 2.5.3, 2.5.4, 3.1.1, 3.2.2, 3.2.6, 3.3.7. AA for 1.3.4, 1.3.5, 1.4.3, 1.4.4, 1.4.10, 1.4.11, 1.4.12, 1.4.13, 2.4.7, 2.4.11, 2.5.7, 2.5.8, 3.1.2, 3.2.4, 3.3.4, 3.3.8, 4.1.3. AAA for 2.3.3 and 2.4.13. Any AAA citation is a Sleak house bar above the AA floor in O1.
Some principles are editor additions for gaps that no input covered. They say "editor addition" in the source line. Verify those sources before they go into Sleak.

How to read one entry:
- The id is the part letter plus a number. Ids are stable. Do not renumber; add new items at the end of a part.
- Rule: one imperative sentence.
- Why: one sentence.
- Check: how to verify it. A script can run most checks.
- Source: URL or standard.
- Sleak: covered, partial or missing. Covered and partial name the Sleak file.

Where sources disagree, the entry says so in its Rule or Why line.

## Counts

Total: 500 principles in 25 parts. Covered by Sleak: 107. Partial: 86. Missing: 307.
Change from the draft: 445 + 59 critic additions - 4 retired (G28, H13, Q24, Q25) = 500. Covered went from 108 to 107 (H13 retired). Partial went from 82 to 86 (D31, D34, F28, W3 are partial). Missing went from 255 to 307.
Inputs: about 330 Sleak rules, 29 five-states video rules (the five-states rule plus L1-L8, E1-E5, R1-R5, F1-F5, O1-O5; all included, marked "video" with their code), 504 researched principles, and the critic's additions. About 30 entries are editor additions.

Per part (total, covered, partial, missing):
- A. Foundations of hierarchy: 21 total, 4 covered, 6 partial, 11 missing.
- B. Layout and spacing: 17 total, 6 covered, 2 partial, 9 missing.
- C. Typography: 25 total, 9 covered, 7 partial, 9 missing.
- D. Color and contrast: 34 total, 13 covered, 9 partial, 12 missing.
- E. Shape, depth, icons and imagery: 22 total, 7 covered, 5 partial, 10 missing.
- F. Components and controls: 30 total, 10 covered, 3 partial, 17 missing.
- G. States (loading, empty, error, partial, offline, overflow): 31 total, 3 covered, 6 partial, 22 missing.
- H. Forms and input: 49 total, 10 covered, 11 partial, 28 missing.
- I. Navigation and wayfinding: 14 total, 1 covered, 2 partial, 11 missing.
- J. Search, filter, tables and data: 23 total, 1 covered, 0 partial, 22 missing.
- K. Feedback, notifications, recovery and real-time: 27 total, 4 covered, 8 partial, 15 missing.
- L. Motion: 20 total, 8 covered, 2 partial, 10 missing.
- M. Performance as UX: 12 total, 0 covered, 2 partial, 10 missing.
- N. Content and microcopy: 23 total, 11 covered, 4 partial, 8 missing.
- O. Accessibility: 23 total, 9 covered, 3 partial, 11 missing.
- P. Inclusion and internationalization: 18 total, 0 covered, 1 partial, 17 missing.
- Q. Cognition and UX laws: 24 total, 3 covered, 6 partial, 15 missing.
- R. Trust, ethics and dark patterns: 16 total, 0 covered, 1 partial, 15 missing.
- S. Responsive, touch and platform: 15 total, 0 covered, 3 partial, 12 missing.
- T. Data visualization: 14 total, 0 covered, 1 partial, 13 missing.
- U. Onboarding, help, settings and power users: 10 total, 0 covered, 1 partial, 9 missing.
- V. Process and review: 18 total, 8 covered, 2 partial, 8 missing.
- W. Live streaming and overlays: 5 total, 0 covered, 1 partial, 4 missing.
- X. AI features: 5 total, 0 covered, 0 partial, 5 missing.
- Y. Sound and haptics: 4 total, 0 covered, 0 partial, 4 missing.

## Biggest gaps in Sleak

These are the 18 most valuable missing areas, in order of value.
1. Data states beyond the happy path: the five states, null versus [], zero versus missing, refetch, partial failure, overflow data (G1-G32).
2. Tables, search, filters, pagination, selection and bulk actions (J1-J23).
3. Validation timing and error recovery in forms, plus dates, passwords and file upload (H19-H33, H44-H50).
4. Real-time and live data: freshness, pacing, no reorder under the pointer, offline banners, conflicts and presence (K17-K21, K24-K25, G29-G30).
5. Navigation and information architecture: visible nav, location, URL state, information scent, active workspace (I1-I14).
6. Trust and dark patterns, including consent, privacy defaults and gamification (R1-R16).
7. Performance as UX: Core Web Vitals, long tasks, layout shift from late content and fonts (M1-M12).
8. Internationalization and RTL: expansion, logical properties, plurals, locale formats, relative time and time zones (P5-P18).
9. Data visualization and dashboards (T1-T14).
10. Keyboard and focus details: composite widgets, focus not obscured, focus never on body, name contains label, dialog focus (O3, O6, O8, O10, O11, F23-F25).
11. Notification system: message type by cause, toast rules, urgency, opt-in, banners, autosave status (K6-K9, K26-K27, G31).
12. Cognitive laws and the ten heuristics as a review lens (Q1-Q23, Q26).
13. Touch, gestures and drag and drop with non-gesture alternatives (S8-S10, F14).
14. Onboarding, help, settings and command palette (U1-U10).
15. UX metrics, friction logs, UX debt and a critique rubric (V5, V7-V9, V14, V16-V18).
16. Live streaming overlays: safe area, glance reading, alert flashing and alert audio (W1-W5).
17. AI features: capability, correction, attribution and global controls (X1-X5).
18. Sound, haptics and component contracts missing from F: inline edit, copy, hidden versus disabled (Y1-Y4, F26-F30).

## Open conflicts to settle with aaoa

- Body line height: Butterick 1.2-1.45 versus Sleak 1.5-1.6 (C5).
- Loader delay and hold: Vercel 150-300 ms delay and 300-500 ms hold versus the video's 500 ms delay and 200 ms hold (G3).
- Exit easing: NN/g and Material use ease-in for exits; Sleak forbids ease-in on UI (L7).
- Validation timing: GOV.UK says on submit; NN/g and Baymard say on blur (H19).
- Required marking: GOV.UK marks optional; Wix uses asterisks for required (H6).
- Equal-weight consent buttons (R7) are an exception to the scarce-accent rule (D1).

## Part A. Foundations of hierarchy

**A1. One dominant element per group**
- Rule: Give each group exactly one element that reads first, and rank the rest as secondary or tertiary.
- Why: Equal emphasis makes users scan everything to find the point.
- Check: Squint or blur the screenshot. Count the elements that share the top emphasis in each group. The count must be 1.
- Source: https://refactoringui.com/ ("Not all elements are equal"); https://design-system.service.gov.uk/components/button/
- Sleak: partial (references/color.md, SKILL.md core rules)

**A2. De-emphasize to emphasize**
- Rule: Make the important item stand out by toning down its competitors (lighter weight, lower contrast, smaller), not by making it louder.
- Why: When everything gets louder, emphasis cancels out.
- Check: Each secondary item uses a lower-contrast text token or a lighter weight than the primary content.
- Source: https://refactoringui.com/ (Hierarchy chapter)
- Sleak: partial (references/color.md, "demote the rest")

**A3. Rank with size, weight and color together**
- Rule: Make each hierarchy tier differ from the tier below in at least two of size, weight and color; balance a heavy weight with lower contrast.
- Why: Size-only hierarchy gives oversized text and wasted space.
- Check: For each text tier, compare computed size, weight and color with the next tier. At least two differ.
- Source: https://refactoringui.com/ ("Size isn't everything", "Balance weight and contrast")
- Sleak: partial (references/layout-spacing.md)

**A4. Keep visual rank apart from document rank**
- Rule: Choose heading tags for document structure and choose the visual style by role; a section title can look small.
- Why: Semantics must not dictate visual loudness, and visual style must not break the outline.
- Check: Heading levels are in order with one h1. Visual size comes from a role token, not from the tag.
- Source: https://refactoringui.com/ ; https://atlassian.design/foundations/typography
- Sleak: partial (references/accessibility.md)

**A5. Put the most important things at the top and leading side**
- Rule: Place the primary action and the key information in the first screenful, at the top and leading edge.
- Why: People read top to bottom and leading to trailing.
- Check: At 1366x768 and 360x740, the primary action and key value are visible without scrolling.
- Source: https://developer.apple.com/design/human-interface-guidelines/layout
- Sleak: missing

**A6. Labels are a last resort**
- Rule: Omit a label when the format already identifies the value; otherwise merge label and value into one phrase ("12 left in stock").
- Why: "Label: value" rows give everything equal weight.
- Check: Find every "Label: value" row. Each one is justified or merged into a phrase.
- Source: https://refactoringui.com/previews/labels-are-a-last-resort/
- Sleak: missing

**A7. Weight labels by what users scan for**
- Rule: On dashboards make labels quieter than values; on spec pages, where users scan for the label, make the label darker and the value only slightly lighter.
- Why: The thing users look for must carry the weight.
- Check: Dashboard labels have lower contrast than their values. Spec-table labels are not lighter than values.
- Source: https://refactoringui.com/previews/labels-are-a-last-resort/
- Sleak: missing

**A8. Squint test**
- Rule: Blur the screen and confirm the intended order of importance still shows.
- Why: Blur removes detail and leaves only hierarchy.
- Check: Apply a 6-8px blur to a screenshot. The first three things you see match the intended ranking.
- Source: https://refactoringui.com/ ; Sleak
- Sleak: covered (references/layout-spacing.md)

**A9. Main task found in three seconds**
- Rule: Make the main task obvious within 3 seconds; cover everything except one element and that element must be the main task.
- Why: If the main task needs searching, the hierarchy failed.
- Check: Thumb test and a 5-second test with one person who has not seen the screen.
- Source: Sleak; https://www.nngroup.com/articles/principles-visual-design/
- Sleak: covered (references/color.md)

**A10. Isolation raises rank**
- Rule: Give more surrounding space to more important blocks.
- Why: An isolated element draws the eye.
- Check: The primary block has more surrounding space than any secondary block in the same view.
- Source: https://atlassian.design/foundations/spacing (Hierarchy)
- Sleak: missing

**A11. About three text sizes per screen**
- Rule: Use at most about three distinct text sizes on one screen, plus a metric size where data needs it.
- Why: More sizes blur the order the eye travels.
- Check: Count distinct computed font sizes in the viewport. Flag more than 4.
- Source: https://www.nngroup.com/articles/principles-visual-design/
- Sleak: missing

**A12. Distinctiveness with restraint (Von Restorff)**
- Rule: Make critical content and the key action distinct, but emphasize at most one item per group, and never by color alone or by motion alone.
- Why: Too much emphasis makes elements compete and look like ads.
- Check: One emphasized item per group. It still stands out in grayscale and with reduced motion.
- Source: https://lawsofux.com/von-restorff-effect/
- Sleak: partial (references/color.md)

**A13. Do not look like an ad**
- Rule: Do not give important content ad sizes, ad positions (top banner, right rail) or ad styling.
- Why: Banner blindness makes users skip it.
- Check: Key content is not in a 728x90, 300x250 or similar slot, and is not a lone saturated box in a side rail.
- Source: https://lawsofux.com/selective-attention/
- Sleak: missing

**A14. Same function looks the same**
- Rule: Style items with the same function alike, and make items with different functions look different (a badge never looks like a button).
- Why: Similarity tells users what things do.
- Check: Collect all clickable and non-clickable chips. No non-clickable item shares the button style.
- Source: https://lawsofux.com/law-of-similarity/ ; Sleak
- Sleak: covered (references/layout-spacing.md)

**A15. Choose one personality**
- Rule: Decide the tone once (typeface, radius, color temperature, copy voice) and apply it everywhere.
- Why: Mixed personalities look incoherent.
- Check: Radius tokens, font families and tone of voice follow one written personality statement.
- Source: https://refactoringui.com/ ("Choose a personality")
- Sleak: missing

**A16. Brand lives in details, not in loud chrome**
- Rule: Express brand through small upgrades to defaults (accent border, custom bullet, decorated background) instead of large saturated areas.
- Why: Personality without noise keeps the primary action readable.
- Check: No saturated block larger than the primary button exists only for brand.
- Source: https://refactoringui.com/ ("Supercharge the defaults")
- Sleak: missing

**A17. Remove until it breaks**
- Rule: Remove each element that does not support a user goal; stop when one more removal would hurt function.
- Why: Every extra element competes with the useful ones.
- Check: For each element, name the task it supports. Delete those with none.
- Source: https://www.nngroup.com/articles/ten-usability-heuristics/ (H8); https://lawsofux.com/occams-razor/
- Sleak: partial (references/ux.md)

**A18. Minimal is not simple**
- Rule: Do not remove labels, critical information or hidden options to look clean.
- Why: Over-reduced designs turn abstract and hard to use.
- Check: Usability test: users still find every needed option.
- Source: https://lawsofux.com/hicks-law/ ; Sleak
- Sleak: covered (references/ux.md)

**A19. Pretty is not proof**
- Rule: Test the polished build for usability problems; do not take attractive visuals as evidence it works.
- Why: Attractive design feels easier and hides flaws from testers (aesthetic-usability effect).
- Check: Task tests run on the polished build, with failures recorded.
- Source: https://lawsofux.com/aesthetic-usability-effect/
- Sleak: missing

**A20. Design with real content**
- Rule: Build mockups and prototypes from real or realistic content (real names, real lengths, real counts), and switch off lorem ipsum before mid fidelity.
- Why: Fake copy hides layout and usability problems that appear once real content has different characteristics.
- Check: Search design files and fixtures for "lorem". None in mid- or high-fidelity work.
- Source: https://www.nngroup.com/videos/fake-copy/
- Sleak: missing

**A21. Delight sits on top of usability**
- Rule: Add delight (playful copy, mascot moments, celebratory motion) only to flows that already work, are reliable and are usable, and spend first on deep delight: flow with no friction.
- Why: Surface delight on a weak product reads as a gimmick (Walter's hierarchy of needs).
- Check: Each delight item names a flow that passes its usability checks.
- Source: https://www.nngroup.com/articles/theory-user-delight/
- Sleak: missing

## Part B. Layout and spacing

**B1. One spacing scale, tokens only**
- Rule: Take every margin, padding and gap from one token scale (for example 2, 4, 8, 12, 16, 24, 32, 40, 48, 64, 80, 96 px).
- Why: Fixed choices give consistency and faster decisions.
- Check: Grep styles for spacing values not in the scale. Zero allowed.
- Source: https://carbondesignsystem.com/elements/spacing/overview/ ; https://atlassian.design/foundations/spacing
- Sleak: covered (references/layout-spacing.md)

**B2. Base 4, mostly 8**
- Rule: Build spacing on a 4px base, using multiples of 8 for most gaps and 2, 4, 12 only for compact UI.
- Why: Predictable math keeps alignment across components.
- Check: Computed padding and gap values are multiples of 4.
- Source: https://atlassian.design/foundations/spacing ; https://carbondesignsystem.com/elements/2x-grid/overview/
- Sleak: covered (references/layout-spacing.md)

**B3. Gap size signals grouping level**
- Rule: Use 0-8px inside components, 12-24px between components, and 32-80px between page sections.
- Why: The size of a gap tells the level of grouping.
- Check: Inside gaps are smaller than between-component gaps, which are smaller than section gaps.
- Source: https://atlassian.design/foundations/spacing
- Sleak: partial (references/layout-spacing.md)

**B4. Related items sit closer**
- Rule: Place related items closer together than unrelated items, and space repeating items identically.
- Why: White space is the strongest grouping cue.
- Check: For any element, the gap to its own group is smaller than the gap to the next group.
- Source: https://lawsofux.com/law-of-proximity/ ; https://atlassian.design/foundations/spacing
- Sleak: covered (references/layout-spacing.md)

**B5. Headings attach to what follows**
- Rule: Make the space above a heading larger than the space below it.
- Why: Equal space makes it unclear which content the heading owns.
- Check: For every heading, measured margin above is greater than margin below.
- Source: https://refactoringui.com/ ("Avoid ambiguous spacing")
- Sleak: missing

**B6. Start with too much space**
- Rule: Start with generous spacing and tighten until it fits, instead of starting dense.
- Why: Removing space is easier to judge than adding it.
- Check: Each dense region has a stated reason (data table, developer tool).
- Source: https://refactoringui.com/ ("Start with too much white space")
- Sleak: missing

**B7. Do not fill the whole screen**
- Rule: Give forms, prose and card groups a max-width instead of stretching them to the viewport.
- Why: Over-wide layouts break reading and scanning.
- Check: At 1920px width, every form, text block and card group has a max-width.
- Source: https://refactoringui.com/ ("You don't have to fill the whole screen")
- Sleak: partial (references/typography.md, line length)

**B8. Keep rhythm, break it on purpose**
- Rule: Repeat uniform spacing, break it only for deliberate emphasis, and adjust optically when the math looks wrong.
- Why: Rhythm aids scanning; optical weight can skew perceived space.
- Check: Each spacing deviation has a written reason.
- Source: https://atlassian.design/foundations/spacing (Rhythm, Optical adjustment)
- Sleak: missing

**B9. Step spacing down at small sizes**
- Rule: At smaller breakpoints move one or more steps down the same scale (for example 24 to 12) instead of scaling by percent.
- Why: Relative sizing does not scale linearly.
- Check: The same slot uses a smaller token at 768px than at 1440px.
- Source: https://carbondesignsystem.com/elements/spacing/overview/ ; https://refactoringui.com/
- Sleak: missing

**B10. Column grid per breakpoint**
- Rule: Use a column grid per breakpoint (for example 4, 8 and 16 columns) with fixed outer margins of 16-24px.
- Why: A shared structure aligns content across views.
- Check: Content edges snap to column lines at each breakpoint.
- Source: https://carbondesignsystem.com/elements/2x-grid/overview/
- Sleak: missing

**B11. Size by content, not by column fraction**
- Rule: Give fixed-purpose parts (sidebars, forms) explicit widths and let the main area be fluid.
- Why: Forcing everything into equal columns gives awkward widths.
- Check: Sidebar and form widths are explicit tokens, not default column fractions.
- Source: https://refactoringui.com/ ("Grids are overrated")
- Sleak: missing

**B12. Prefer space over boxes and lines**
- Rule: Group with space first, a shared background second and a border last; do not box every group.
- Why: Too many containers and borders create noise.
- Check: Count borders and boxed groups per view. Each one has a reason.
- Source: https://refactoringui.com/ ("Use fewer borders"); https://lawsofux.com/law-of-common-region/ ; Sleak
- Sleak: covered (references/layout-spacing.md)

**B13. Indent to show subordination**
- Rule: Show that an item belongs under another by indentation, not by a new container.
- Why: Indentation reads as hierarchy with no extra chrome.
- Check: Nested settings and sub-items use an indent step from the spacing scale.
- Source: https://developer.apple.com/design/human-interface-guidelines/layout
- Sleak: missing

**B14. Connect dependent items**
- Rule: Link items that depend on each other with a shared color, a line or an arrow.
- Why: Visually connected items read as more related than near items.
- Check: Steps in a sequence and linked cards show a visible connector.
- Source: https://lawsofux.com/law-of-uniform-connectedness/
- Sleak: missing

**B15. No full-bleed section dividers**
- Rule: Separate sections with space or surface tiers; if a line is needed, inset it to the content column.
- Why: Full-width rules chop the page and add noise.
- Check: Zero or one section rule per page. No line touches a rounded card edge.
- Source: Sleak
- Sleak: covered (references/layout-spacing.md)

**B16. Responsive by flow**
- Rule: Avoid fixed widths and heights; let content flow, with images at max-width 100% and height auto.
- Why: Fixed sizes break at unknown widths and text sizes.
- Check: Grep for fixed px width and height on content containers.
- Source: Sleak; https://developer.apple.com/design/human-interface-guidelines/layout
- Sleak: covered (references/layout-spacing.md)

**B17. A short list of aspect ratios**
- Rule: Constrain media and cards to a short list of ratios (1:1, 3:2, 4:3, 16:9, 2:1).
- Why: Few ratios keep grids tidy.
- Check: All image and card ratios are on the list.
- Source: https://carbondesignsystem.com/elements/2x-grid/overview/
- Sleak: missing

## Part C. Typography

**C1. Type scale by role**
- Rule: Take every text size from one scale built from a 16px base and a fixed ratio, and name each step by role.
- Why: Arbitrary sizes destroy hierarchy.
- Check: All computed font sizes belong to the scale.
- Source: https://carbondesignsystem.com/elements/typography/overview/ ; https://atlassian.design/foundations/typography ; Sleak
- Sleak: covered (references/typography.md)

**C2. Body size floors**
- Rule: Set product body text at 14px or more (16-18 preferred), long-form text at 16px or more, and mobile web body at 16px or more.
- Why: Readable sizes reduce effort.
- Check: Scan computed sizes per role against the floors.
- Source: https://practicaltypography.com/point-size.html ; https://atlassian.design/foundations/typography ; Sleak
- Sleak: covered (references/typography.md)

**C3. Platform minimum sizes**
- Rule: Never go below 11pt on iOS or 10pt on macOS (Apple HIG minimums), or 12px on the web (Sleak house rule), and use those only for metadata and fine print.
- Why: Smaller text fails readability.
- Check: Flag any computed size under the platform minimum.
- Source: https://developer.apple.com/design/human-interface-guidelines/typography (the HIG gives point sizes for Apple platforms only; the 12px web floor is a Sleak house rule, not an HIG fact)
- Sleak: partial (references/typography.md)

**C4. Line length**
- Rule: Keep body lines at about 45-75 characters (start near 55ch) and side text at 35-45ch; headings may break this.
- Why: Long lines lose the return position.
- Check: Measure characters per line on prose. Body max-width is set in ch.
- Source: https://practicaltypography.com/line-length.html ; Sleak
- Sleak: covered (references/typography.md)

**C5. Line height paired with size**
- Rule: Define each text style as a size and line-height pair (for example 14/20, 16/24); use about 1.4-1.6 for body, 1.1-1.25 for display, and more for wide lines.
- Why: Leading falls as size grows and rises with line length. Sources differ (Butterick says 1.2-1.45, Sleak says 1.5-1.6); pick one value per token.
- Check: Every text token has both values. Body line-height is unitless.
- Source: https://practicaltypography.com/line-spacing.html ; https://refactoringui.com/previews/line-height-is-proportional ; Sleak
- Sleak: partial (references/typography.md)

**C6. Tight leading only on short lines**
- Rule: Use line-height under 1.2 only where height is constrained, and only for text of one or two lines.
- Why: Tight leading over three lines hurts reading.
- Check: Any element with line-height under 1.2 never wraps past 2 lines.
- Source: https://developer.apple.com/design/human-interface-guidelines/typography
- Sleak: missing

**C7. Few weights, no thin small text**
- Rule: Use about three weights (regular, medium or semibold, bold) and no weight under 400 below 24px.
- Why: Thin weights fail legibility at small sizes.
- Check: No computed font-weight under 400 on text under 24px.
- Source: https://developer.apple.com/design/human-interface-guidelines/typography ; https://carbondesignsystem.com/elements/typography/overview/
- Sleak: covered (references/typography.md)

**C8. Bold is scarce**
- Rule: Bold only short spans; never bold a whole paragraph and never combine bold and italic.
- Why: Overuse cancels emphasis.
- Check: No paragraph is fully bold. Weights 800-900 appear only at heading size.
- Source: https://practicaltypography.com/bold-or-italic.html ; https://atlassian.design/foundations/typography
- Sleak: missing

**C9. Emphasize by weight in sans-serif**
- Rule: In sans-serif UI text, emphasize with weight; keep italic for titles, terms and captions.
- Why: Italic is weak in sans-serif faces.
- Check: Emphasis spans use font-weight, not font-style.
- Source: https://practicaltypography.com/bold-or-italic.html
- Sleak: missing

**C10. Small heading steps, few levels**
- Rule: Make in-content headings only visibly larger than body (ratio under 2) and use at most three levels per view, preferably two.
- Why: Space and restraint show structure better than size.
- Check: Heading-to-body size ratio and number of heading levels per view.
- Source: https://practicaltypography.com/headings.html
- Sleak: missing

**C11. Headings are short signposts**
- Rule: Keep headings to one line, in sentence case, start-aligned, not underlined and not hyphenated.
- Why: Long, decorated headings slow scanning.
- Check: Headings fit one line at desktop width and have hyphens: none.
- Source: https://practicaltypography.com/headings.html ; Sleak
- Sleak: partial (references/content-copy.md, sentence case)

**C12. All caps: one line, with tracking**
- Rule: Use all caps only for single-line labels and short captions, with 0.05-0.12em letter-spacing, set through text-transform.
- Why: Caps slow reading and need air.
- Check: Uppercase elements are one line and have letter-spacing of 0.05em or more.
- Source: https://practicaltypography.com/all-caps.html ; https://practicaltypography.com/letterspacing.html
- Sleak: partial (references/content-copy.md, little UPPERCASE)

**C13. Tracking follows size**
- Rule: Leave body letter-spacing at 0, tighten large headlines, and loosen only tiny text and caps.
- Why: Fonts are spaced for body sizes.
- Check: Body letter-spacing is 0. Display text has zero or negative tracking.
- Source: https://practicaltypography.com/letterspacing.html ; Sleak
- Sleak: covered (references/typography.md)

**C14. Start-align running text**
- Rule: Start-align paragraphs, center at most 3 short lines, and do not justify body text.
- Why: Centered and justified blocks have ragged or uneven edges.
- Check: No centered block over 3 lines. No text-align: justify without hyphens: auto.
- Source: https://practicaltypography.com/centered-text.html ; https://practicaltypography.com/justified-text.html ; Sleak
- Sleak: covered (references/typography.md)

**C15. Hyphenation by context**
- Rule: Turn hyphenation off in headings, leave it optional in start-aligned text, and turn it on for justified text and narrow columns.
- Why: Hyphens in short text cause more problems than they solve.
- Check: hyphens: none on headings; hyphens: auto where justified.
- Source: https://practicaltypography.com/hyphenation.html
- Sleak: missing

**C16. Underline and link color are reserved**
- Rule: Do not underline or link-color text that is not a link, and do not color non-clickable text like a link.
- Why: Users click what looks like a link.
- Check: Only anchors carry the link color or underline.
- Source: https://practicaltypography.com/underlining.html ; https://refactoringui.com/
- Sleak: partial (references/accessibility.md, underline body links)

**C17. Baseline-align mixed sizes**
- Rule: Align text of different sizes on one line by the baseline, not the vertical center.
- Why: Center-aligned mixed type looks misaligned.
- Check: Inline pairs of different sizes use align-items: baseline.
- Source: https://refactoringui.com/ ("Baseline, not center")
- Sleak: missing

**C18. Two families at most**
- Rule: Use one or two typefaces plus a mono for code, and prefer the system font when the brand allows.
- Why: Consistency and platform feel.
- Check: At most two text families plus mono are loaded.
- Source: https://developer.apple.com/design/human-interface-guidelines/typography ; Sleak
- Sleak: covered (references/typography.md)

**C19. Survive text scaling to 200%**
- Rule: Use relative units so text scales to 200% with no clipping, and let single-line rows grow to more lines.
- Why: Low-vision users enlarge text without assistive tech (WCAG 1.4.4).
- Check: Set root font size to 200%. No clipped or overlapping text.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/resize-text.html ; https://developer.apple.com/design/human-interface-guidelines/accessibility
- Sleak: covered (references/accessibility.md, references/typography.md)

**C20. Productive type in tools, expressive type in marketing**
- Rule: Use fixed heading sizes and a small ratio inside the product, and fluid headings with a large ratio only on marketing pages.
- Why: Product UI needs stable density; marketing needs impact.
- Check: App routes use fixed heading tokens. Only marketing routes use clamp() headings.
- Source: https://carbondesignsystem.com/elements/typography/overview/ ; https://atlassian.design/foundations/typography ; Sleak
- Sleak: partial (references/typography.md)

**C21. Metrics get their own style**
- Rule: Give key numbers a dedicated metric text style, bolder and larger than body, with a quiet label.
- Why: Numbers are scanned first on dashboards.
- Check: KPI values use a metric token distinct from headings.
- Source: https://atlassian.design/foundations/typography
- Sleak: missing

**C22. Running text stays neutral**
- Rule: Keep body text neutral; use color in text only for links, status and code.
- Why: Colored text becomes a signal.
- Check: Text colors outside links, status and code resolve to neutral tokens.
- Source: https://carbondesignsystem.com/elements/typography/overview/ ; Sleak
- Sleak: partial (references/color.md)

**C23. Dark gray, not pure black**
- Rule: Use a dark tinted gray for body text instead of #000 on #fff.
- Why: Pure black on white glares on screens.
- Check: No text color is exactly #000 on a #fff background.
- Source: https://practicaltypography.com/color.html ; Sleak
- Sleak: covered (references/color.md)

**C24. Tabular numbers where numbers align**
- Rule: Use tabular figures (font-variant-numeric: tabular-nums) in tables, timers, prices and any changing number.
- Why: Proportional digits make columns ragged and live numbers jitter.
- Check: Numeric table cells and live counters compute to tabular-nums.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/font-variant-numeric (editor addition)
- Sleak: missing

**C25. Balance short headings, avoid orphans**
- Rule: Use text-wrap: balance on headings and text-wrap: pretty on short paragraphs.
- Why: A single word on the last line of a heading looks broken.
- Check: Headings compute to text-wrap: balance.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/text-wrap (editor addition)
- Sleak: missing

## Part D. Color and contrast

**D1. Scarce accent**
- Rule: Use full accent saturation on one focal point per view (rarely two), for the single most important task.
- Why: Scarcity is what makes emphasis work.
- Check: Count full-accent elements per view. 4 or more is High.
- Source: Sleak; https://atlassian.design/foundations/color (emphasis levels)
- Sleak: covered (references/color.md)

**D2. Three color tiers**
- Rule: Use a primary accent, accent tints at 0.08, 0.12 and 0.24 opacity for selected, hover, focus and progress only, and neutrals for the rest.
- Why: Tiers keep color meaning predictable.
- Check: Every accent use maps to one tier and one allowed purpose.
- Source: Sleak
- Sleak: covered (references/color.md)

**D3. Define the palette up front**
- Rule: Define 8-10 grays and 5-10 shades per hue on a 100-900 scale, and pick only from them.
- Why: Ad hoc colors drift.
- Check: All colors in code resolve to palette tokens.
- Source: https://refactoringui.com/previews/building-your-color-palette/ ; Sleak
- Sleak: partial (references/color.md, monochromatic ramp)

**D4. Role tokens, not hex values**
- Rule: Reference colors by role (background, layer, border, text, link, icon, focus, status) so a theme swaps values while names stay.
- Why: Roles make dark mode and rebrands mechanical.
- Check: Lint: no raw hex, rgb or hsl outside the token files.
- Source: https://carbondesignsystem.com/elements/color/overview/ ; https://atlassian.design/foundations/color
- Sleak: covered (references/design-systems.md)

**D5. Do not repurpose a token**
- Rule: Use each color token only for its stated role (a border token never colors text; a text token never fills a background).
- Why: Misused tokens break in other themes.
- Check: Token usage audit by CSS property.
- Source: https://developer.apple.com/design/human-interface-guidelines/color
- Sleak: missing

**D6. Semantic colors have one meaning**
- Rule: Reserve info, success, warning, danger (and optional discovery) for status, give each a fixed icon, and never reuse a status color for decoration.
- Why: Consistent meaning builds trust.
- Check: Status colors appear only on status UI, each paired with its icon.
- Source: https://atlassian.design/foundations/color ; https://atlassian.design/foundations/content/designing-messages ; Sleak
- Sleak: partial (references/color.md, three system colors)

**D7. Neutrals carry the brand hue**
- Rule: Tint every neutral with saturation above 0 using the accent hue, at about 6-15% saturation, from one --accent-h variable.
- Why: Off-hue grays look dirty next to the brand.
- Check: Every non-achromatic neutral token has the accent hue.
- Source: Sleak; https://refactoringui.com/ ("Greys don't have to be grey")
- Sleak: covered (references/color.md)

**D8. Shift hue, keep chroma across shades**
- Rule: Build lighter and darker shades by shifting toward a neighboring hue and keeping chroma, not by mixing with pure black or white.
- Why: Lightness-only shifts look washed out.
- Check: Light tints and dark shades keep visible chroma in OKLCH.
- Source: https://refactoringui.com/ ; Sleak
- Sleak: covered (references/color.md)

**D9. No gray text on colored backgrounds**
- Rule: On a colored fill, use a text color of the same hue (or white with alpha), and use full-strength text on accent tints.
- Why: Gray looks dead and often fails contrast on color.
- Check: Text on colored fills uses a hue-matched token and passes 4.5:1.
- Source: https://refactoringui.com/ ; Sleak
- Sleak: partial (references/contrast.md)

**D10. Accessible does not mean dull**
- Rule: Reach contrast by flipping the scheme (dark colored text on a light tint of the same hue) instead of graying the color out.
- Why: The color stays vivid and passes.
- Check: Colored badges and alerts pass 4.5:1 without gray text.
- Source: https://refactoringui.com/ ("Accessible doesn't have to mean ugly")
- Sleak: missing

**D11. Text contrast thresholds**
- Rule: Give text under 24px (or under 18.5px bold) at least 4.5:1, larger text at least 3:1, and do not round ratios.
- Why: WCAG 1.4.3 AA legibility; 4.499:1 fails.
- Check: Script each text node: if ratio under 4.5, assert size 24px or more, or 18.5px or more at weight 700.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
- Sleak: covered (references/contrast.md)

**D12. WCAG and APCA both, on rendered pixels**
- Rule: Pass both WCAG AA and the APCA Lc target for the role, measured on painted pixels in the real polarity.
- Why: Tokens lie after opacity, cascade and overlays.
- Check: Sample rendered pixels in a browser and compute both scores.
- Source: Sleak; https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
- Sleak: covered (references/contrast.md)

**D13. Placeholder, hover and tooltip text count**
- Rule: Hold placeholder text and text shown on hover or focus to the same text contrast rules.
- Why: Pale placeholders are a common failure.
- Check: Measure ::placeholder and tooltip text against their backgrounds.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
- Sleak: partial (references/contrast.md)

**D14. Exemptions are narrow**
- Rule: Skip contrast only for truly inactive controls, pure decoration and required logotypes; a low-contrast style choice is not exempt.
- Why: Authors over-claim exemptions.
- Check: Each low-contrast element is disabled, decorative or a logo.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
- Sleak: partial (references/contrast.md)

**D15. Non-text contrast 3:1 for controls and states**
- Rule: Give control boundaries, checkbox ticks, toggle tracks, focus rings and selected states at least 3:1 against neighbors.
- Why: Users must find controls and read their state (WCAG 1.4.11).
- Check: Measure each control state graphic against its adjacent color.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html ; Sleak
- Sleak: covered (references/contrast.md)

**D16. Never color alone**
- Rule: Pair every color-coded meaning (error, required, status, selection, series, link) with text, an icon, a shape or an underline.
- Why: Color-blind users and monochrome displays lose the signal (WCAG 1.4.1).
- Check: View the screen in grayscale. Every state is still clear.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html ; Sleak
- Sleak: covered (references/contrast.md, references/accessibility.md)

**D17. Inline links need more than color**
- Rule: Underline links in body text, or give them 3:1 against surrounding text plus an underline on hover and focus.
- Why: Color-blind users cannot find color-only links (G183).
- Check: Measure link color against body text and check for underline.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html ; Sleak
- Sleak: covered (references/accessibility.md)

**D18. State colors move in measured steps**
- Rule: Derive hover, selected and active from the base value by fixed steps (for example half, one and two steps) and use the same logic in every component.
- Why: Predictable states look like one system.
- Check: State tokens for all components follow the same step offsets.
- Source: https://carbondesignsystem.com/elements/color/overview/
- Sleak: missing

**D19. Selected is not focused**
- Rule: Use a selected treatment and a separate focus ring; when both apply, show both.
- Why: Keyboard users need to see focus and selection at once.
- Check: A selected and focused item shows both treatments.
- Source: https://atlassian.design/foundations/color
- Sleak: missing

**D20. Disabled reads as inactive**
- Rule: Render disabled controls in the neutral gray family with no hover or focus change, and keep them perceivable (APCA Lc 15-30).
- Why: Gray means inactive; invisible disabled controls hide options.
- Check: Disabled controls use the disabled token and ignore hover.
- Source: https://carbondesignsystem.com/elements/color/overview/ ; Sleak
- Sleak: partial (references/contrast.md)

**D21. Nested surfaces must differ visibly**
- Rule: Alternate layer colors in light themes, avoid mid-gray fills, and keep nested surfaces more than one tone step apart.
- Why: Adjacent tones blend together.
- Check: Nested surfaces show a visible difference in a screenshot. (The tone-step number came from an unverified Material snippet; treat as a lead.)
- Source: https://carbondesignsystem.com/elements/color/overview/
- Sleak: missing

**D22. Color meaning differs by culture**
- Rule: Check what status colors mean in the target markets and always back them with a text label.
- Why: Red means danger in some cultures and luck or gain in others.
- Check: Every colored state has a label.
- Source: https://developer.apple.com/design/human-interface-guidelines/color
- Sleak: missing

**D23. Test every theme and contrast mode**
- Rule: Supply light and dark values for every custom color and run contrast checks in light, dark and increased-contrast modes, including hover, active, disabled and placeholder.
- Why: A pass in light mode does not carry over.
- Check: The contrast script runs per theme.
- Source: https://developer.apple.com/design/human-interface-guidelines/dark-mode ; Sleak
- Sleak: partial (references/contrast.md)

**D24. Dark mode is designed, not inverted**
- Rule: Slide each role along its range for dark mode and keep each surface's luminance rank; do not invert.
- Why: Inversion breaks saturation and contrast.
- Check: Dark tokens are mapped by hand, not computed by inversion.
- Source: https://developer.apple.com/design/human-interface-guidelines/dark-mode ; Sleak
- Sleak: covered (references/color.md)

**D25. Higher is lighter in dark mode**
- Rule: In dark themes make each raised layer lighter than its parent and never darker.
- Why: Shadows are hard to see on dark surfaces.
- Check: Each nested dark layer has higher luminance than its parent.
- Source: https://atlassian.design/foundations/elevation ; Sleak
- Sleak: covered (references/color.md)

**D26. No pure white blocks in dark UI**
- Rule: Do not place pure white fills or white-background images in a dark theme without softening them.
- Why: Bright patches glare.
- Check: No #fff fill computes in dark theme.
- Source: https://developer.apple.com/design/human-interface-guidelines/dark-mode
- Sleak: missing

**D27. Follow the system theme by default**
- Rule: Follow prefers-color-scheme by default; add an in-app override only when users need it, and persist it.
- Why: Conflicting settings confuse users.
- Check: First load matches the OS theme.
- Source: https://developer.apple.com/design/human-interface-guidelines/dark-mode
- Sleak: missing

**D28. Simulate color-vision deficiency**
- Rule: Review every screen and chart in protanopia, deuteranopia and tritanopia simulation, and avoid red-green and blue-orange as the only difference.
- Why: About 1 in 12 men has a color-vision deficiency.
- Check: DevTools "Emulate vision deficiencies" screenshots for each mode show every state.
- Source: https://developer.chrome.com/docs/devtools/rendering/emulate-css (editor addition)
- Sleak: missing

**D29. Survive forced colors**
- Rule: Test in Windows high contrast (forced-colors: active); use transparent outlines and borders so controls and focus stay visible.
- Why: Forced colors drop backgrounds and shadows, and custom focus styles can vanish.
- Check: Emulate forced-colors: active. Every control boundary and focus ring stays visible.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/@media/forced-colors (editor addition)
- Sleak: missing

**D30. Design in grayscale first**
- Rule: Settle hierarchy in black and white before adding color.
- Why: Color then supports a structure that already works.
- Check: The grayscale version passes the squint test.
- Source: Sleak; https://refactoringui.com/
- Sleak: covered (references/color.md)

**D31. Token tiers: primitive, semantic, component**
- Rule: Keep three token tiers: primitive values (blue-500), semantic aliases that reference them (color.text.link), and optional component tokens that reference semantic ones. Components never reference primitives directly.
- Why: Aliases let a theme or rebrand change one mapping instead of every component.
- Check: Lint component styles: every color, space and radius reference resolves through a semantic token.
- Source: https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/
- Sleak: partial (references/design-systems.md: named tokens defined once, theming swaps values)

**D32. Declare color-scheme**
- Rule: Set color-scheme: light dark on :root and a <meta name="color-scheme" content="light dark"> before any stylesheet, so native form controls, scrollbars and the canvas match the active theme.
- Why: Without it, dark themes ship white scrollbars, light date pickers and a white flash before CSS loads.
- Check: In dark mode, native select, date input and scrollbar render dark. The meta tag is in head before CSS.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/color-scheme
- Sleak: missing

**D33. No flash of the wrong theme**
- Rule: Resolve the saved or system theme before first paint (meta color-scheme plus an inline head script for a saved override), never after hydration.
- Why: A white flash on a dark-theme load is jarring and reads as broken.
- Check: Hard-reload in dark mode with a throttled network and record the first frame. It is dark.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/color-scheme
- Sleak: missing

**D34. Dark gray, not black, for dark surfaces**
- Rule: Use dark gray for the base dark surface instead of pure black, so elevated layers can get lighter and shadows still read.
- Why: Material's baseline dark theme uses dark gray because shadows show better and light text strains eyes less on it.
- Check: The base dark surface token is not #000.
- Source: https://raw.githubusercontent.com/material-components/material-components-android/master/docs/theming/Dark.md
- Sleak: partial (references/color.md: very dark grey instead of #000 on #fff, and elevation governs luminance)

## Part E. Shape, depth, icons and imagery

**E1. Concentric radius**
- Rule: Set child radius = parent radius - padding (border included), clamp at 0, at every nesting level and per corner.
- Why: Equal radii with padding make the inner corner look fat.
- Check: Compute radius - padding for each nested rounded pair. Equal radii with padding over 0 is High.
- Source: Sleak
- Sleak: covered (references/concentric-radius.md)

**E2. Text concentric to the corner**
- Rule: Place the last baseline R from the side and R above the bottom of a card with radius R, using text-box-trim.
- Why: Text that ignores the corner arc looks misplaced.
- Check: Measure the corner offset on rendered pixels.
- Source: Sleak
- Sleak: covered (references/concentric-radius.md)

**E3. A small elevation scale**
- Rule: Use four levels (sunken, default, raised, overlay), each with a paired surface and shadow token.
- Why: A small set keeps depth coherent.
- Check: No shadow value exists outside the tokens.
- Source: https://atlassian.design/foundations/elevation ; Sleak
- Sleak: partial (references/design-systems.md)

**E4. Raise for emphasis, not for grouping**
- Rule: Use raised elevation for movable items or one focal point; group content with space or a border instead.
- Why: Shadows everywhere flatten hierarchy.
- Check: Count shadowed cards per view. A few at most.
- Source: https://atlassian.design/foundations/elevation
- Sleak: missing

**E5. Overlays are few**
- Rule: Reserve overlay elevation for modals, menus, popovers and one floating toolbar; group floating buttons into one toolbar.
- Why: Many floating layers clutter.
- Check: At most one floating toolbar per view.
- Source: https://atlassian.design/foundations/elevation
- Sleak: missing

**E6. Named z-index layers**
- Rule: Give every layer a z-index token (for example nav 200, dialog 300, popup 400, modal 510, flag 600, tooltip 800).
- Why: Stable stacking ends z-index wars.
- Check: Grep for z-index values not from tokens.
- Source: https://atlassian.design/foundations/elevation ; Sleak
- Sleak: covered (references/design-systems.md)

**E7. One light source, two-part shadows**
- Rule: Use one light direction and combine a soft ambient shadow with a tight direct shadow; offset grows with elevation.
- Why: Believable depth.
- Check: All shadow tokens share direction; offset increases with level.
- Source: https://refactoringui.com/ ("Emulate a light source", "Shadows can have two parts")
- Sleak: missing

**E8. Boundaries that must show hit 3:1**
- Rule: Replace decorative borders with space, shadow or a surface shift, but keep a 3:1 boundary where the edge carries meaning (inputs, controls).
- Why: Fewer borders reduce noise; needed edges must be visible.
- Check: Input and control borders pass 3:1.
- Source: https://refactoringui.com/ ("Use fewer borders"); https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html
- Sleak: partial (references/layout-spacing.md, references/ux.md)

**E9. Show that content scrolls under**
- Rule: Give a sticky header a divider or overflow shadow only when content scrolls under it.
- Why: It signals hidden content without permanent chrome.
- Check: Scroll a long page. The header divider appears only after scroll starts.
- Source: https://atlassian.design/foundations/elevation
- Sleak: missing

**E10. Opaque behind text, translucent only for context**
- Rule: Put dense text on opaque or thick materials; use translucency and glass only for light, functional layers.
- Why: Translucency trades contrast for orientation.
- Check: Text over translucent surfaces passes contrast on bright and dark backdrops.
- Source: https://developer.apple.com/design/human-interface-guidelines/materials
- Sleak: missing

**E11. One icon system**
- Rule: Decide icon style once (filled or outline, one stroke width such as 1.5px, one corner style, one size set like 12/16/20/24/32) and ship SVG.
- Why: Mixed sets look unconsidered.
- Check: Audit rendered icons for size set, stroke width and format.
- Source: https://atlassian.design/foundations/iconography ; https://carbondesignsystem.com/elements/icons/usage/ ; Sleak
- Sleak: covered (references/components.md)

**E12. Icon matches its text**
- Rule: Match icon weight to neighboring text, use a fixed icon-to-text size pairing (16 with 14, 20 with 16), and center the icon on the text.
- Why: Optical balance.
- Check: Icon-plus-text pairs use the documented size pairs.
- Source: https://carbondesignsystem.com/elements/icons/usage/ ; Sleak
- Sleak: partial (references/components.md)

**E13. Label icons, drop useless ones**
- Rule: Pair icons with text labels unless the meaning is universal, and remove icons that a label explains better.
- Why: Ambiguous glyphs cost users time.
- Check: Each icon-only control is a standard glyph with an accessible name and a tooltip.
- Source: https://www.nngroup.com/articles/recognition-and-recall/ ; https://www.w3.org/TR/coga-usable/ (4.2.7)
- Sleak: partial (references/components.md)

**E14. Icons are neutral and token-colored**
- Rule: Color icons with icon tokens that match adjacent text; do not put the accent on decorative icons.
- Why: Accent on icons spends scarce emphasis.
- Check: Icon colors come from tokens. Informative icons pass 3:1.
- Source: https://carbondesignsystem.com/elements/icons/usage/ ; Sleak
- Sleak: covered (references/color.md)

**E15. Optical centering of glyphs**
- Rule: Pad asymmetric glyphs (play, arrow) so they look centered, not just box-centered.
- Why: Math-centered glyphs look off.
- Check: Visual review of icon buttons with asymmetric glyphs.
- Source: https://developer.apple.com/design/human-interface-guidelines/icons
- Sleak: partial (references/components.md, rendered padding)

**E16. Do not scale small icons up**
- Rule: Use an icon tile or an illustration for large decorative use instead of blowing up a 16px glyph.
- Why: Scaled strokes look heavy.
- Check: No icon renders above 32px without a tile.
- Source: https://atlassian.design/foundations/iconography
- Sleak: missing

**E17. Icon button geometry**
- Rule: Make icon-only buttons square or circular, give icon+text buttons about half the padding on the icon side, and drive all buttons from one icon-size token and one --pad-y token.
- Why: Consistent geometry looks intentional.
- Check: Measure rendered padding on every button variant.
- Source: Sleak
- Sleak: covered (references/components.md)

**E18. Good images at intended size**
- Rule: Use good photography, never scale a small image up, and render images at or below natural size.
- Why: Poor imagery undermines the whole design.
- Check: Rendered size is at or below naturalWidth and naturalHeight times devicePixelRatio.
- Source: https://refactoringui.com/ (Images)
- Sleak: missing

**E19. Text over images passes at the worst pixel**
- Rule: Put a scrim, overlay or text container behind text on images so the lightest and darkest regions both pass.
- Why: Photo brightness varies.
- Check: Measure contrast at the worst pixel under the text.
- Source: https://refactoringui.com/ ; https://developer.apple.com/design/human-interface-guidelines/materials ; Sleak
- Sleak: covered (references/typography.md, references/contrast.md)

**E20. Design for bad uploads**
- Rule: Constrain user images with fixed ratios, object-fit cropping and a fallback, and test very wide, very tall and tiny images.
- Why: You do not control user input.
- Check: Upload a 4000x200, a 200x4000 and a 32x32 image. Layout holds.
- Source: https://refactoringui.com/ ("Beware user-uploaded content")
- Sleak: missing

**E21. Assets for every density**
- Rule: Ship raster images at 1x, 2x and 3x (or srcset) and use SVG for icons and flat art.
- Why: Pixelation on dense screens.
- Check: Asset audit for srcset and format.
- Source: https://developer.apple.com/design/human-interface-guidelines/images
- Sleak: missing

**E22. Imagery has a purpose and a style**
- Rule: Use an image only when it informs or orients, and keep one illustration and photo style across the product.
- Why: Decorative stock images add load and noise.
- Check: Each image has a stated purpose and alt text, or alt="" when decorative.
- Source: https://refactoringui.com/ (Images); https://www.w3.org/WAI/tutorials/images/ (editor addition)
- Sleak: missing

## Part F. Components and controls

**F1. Three button weights**
- Rule: Use primary solid, secondary outlined and tertiary text buttons, with a difference that survives color blindness; avoid a light-gray secondary fill.
- Why: A gray fill reads as disabled.
- Check: Grayscale screenshot still ranks the three weights.
- Source: Sleak; https://design-system.service.gov.uk/components/button/
- Sleak: covered (references/components.md)

**F2. One primary action per group**
- Rule: Show one primary button per page or group and make the rest secondary or tertiary.
- Why: Competing primaries hide the next step.
- Check: Count primary-styled buttons per group. At most 1.
- Source: https://design-system.service.gov.uk/components/button/ ; Sleak
- Sleak: covered (references/color.md, SKILL.md)

**F3. Verb plus object labels**
- Rule: Label buttons with a specific verb and object in 2-4 words ("Delete folder"), and use the same label for the same command everywhere.
- Why: Specific labels remove hesitation.
- Check: Grep for "OK", "Submit", "Yes", "No", "Click here" as button labels.
- Source: https://www.nngroup.com/articles/ui-copy/ ; https://www.nngroup.com/articles/ok-cancel-or-cancel-ok/ ; Sleak
- Sleak: covered (references/components.md, references/content-copy.md)

**F4. Toggle buttons name what they do next**
- Rule: Label a toggle button with the action it performs now (Pause while playing); label a switch with the setting it controls, not its state.
- Why: Users confuse current state and next state.
- Check: Review every toggle button and switch label.
- Source: https://www.nngroup.com/articles/ui-copy/
- Sleak: missing

**F5. Ellipsis means more input follows**
- Rule: End a command label with an ellipsis when it opens a dialog for more input ("Rename…"), and use it for in-progress states ("Saving…").
- Why: The label predicts what happens on click.
- Check: Menu items that open dialogs end with an ellipsis; direct actions do not.
- Source: https://vercel.com/design/guidelines
- Sleak: missing

**F6. Links navigate, buttons act**
- Rule: Use an anchor with href for navigation and a button for actions, so middle-click, Ctrl+click and right-click work.
- Why: Native link behavior is expected.
- Check: Middle-click every navigation item. Grep for onClick navigation on non-anchors.
- Source: https://vercel.com/design/guidelines ; Sleak
- Sleak: covered (references/ux.md)

**F7. Target size**
- Rule: Make targets at least 24x24 CSS px (WCAG 2.2 AA), 44-48px on touch, with about 8px between adjacent targets; extend hit areas with padding.
- Why: Small targets cause missed taps.
- Check: Script getBoundingClientRect on all interactive elements and flag under 24x24 (or under 44 on touch layouts).
- Source: https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum.html ; https://web.dev/articles/accessible-tap-targets ; Sleak
- Sleak: covered (references/components.md, references/accessibility.md)

**F8. Whole card is the target**
- Rule: If a card has one destination, make the whole card the link with one tab stop, and keep secondary actions above the link layer.
- Why: Clicking card padding that does nothing feels broken.
- Check: Click the card padding. It navigates. Tab: one stop per destination.
- Source: Sleak
- Sleak: covered (references/components.md)

**F9. No nested interactive elements**
- Rule: Never put a button inside a link or a link inside a button, and give presentational cards no pointer cursor.
- Why: Nested controls break keyboard and screen reader behavior.
- Check: DOM lint for interactive descendants of a or button.
- Source: Sleak
- Sleak: covered (references/components.md)

**F10. Avoid disabled buttons**
- Rule: Keep buttons enabled and explain problems on click; if a button must be disabled, say why next to it. In forms, do not disable submit until the form is valid; disable it only while the request is in flight (this includes the former H13).
- Why: Disabled buttons have low contrast, hide the reason and are skipped by screen readers. Users cannot tell why a disabled button does nothing.
- Check: List disabled buttons. Each has a visible reason. Open an empty form: submit is enabled and shows errors on click.
- Source: https://design-system.service.gov.uk/components/button/ ; https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md ; Sleak
- Sleak: covered (references/components.md)

**F11. The default is the safe, common action**
- Rule: Make the common action the visual default, and never make a destructive action the Enter-key default or the initial focus. This is the one home of the destructive-default rule; F17 and K11 point here.
- Why: A dangerous default invites accidents.
- Check: Destructive and irreversible dialogs default focus to Cancel or to nothing.
- Source: https://www.nngroup.com/articles/ok-cancel-or-cancel-ok/ ; https://www.nngroup.com/articles/confirmation-dialog/
- Sleak: partial (references/ux.md)

**F12. One button order everywhere**
- Rule: Follow the platform's confirm and cancel order and keep it identical across the app.
- Why: Consistency beats either order.
- Check: Diff the button order across all dialogs.
- Source: https://www.nngroup.com/articles/ok-cancel-or-cancel-ok/
- Sleak: missing

**F13. Every control shows its states**
- Rule: Give each control distinct enabled, hover, pressed, focus, loading and disabled states, with no font-weight change between states.
- Why: Users need to see what the control is doing; weight changes shift layout.
- Check: Screenshot every state of every control variant.
- Source: Sleak
- Sleak: covered (references/components.md, references/ux.md)

**F14. Act on release, allow abort**
- Rule: Fire actions on pointer up, not down, so users can slide off to cancel.
- Why: Prevents accidental activation (WCAG 2.5.2).
- Check: Grep for actions bound to mousedown or pointerdown.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/pointer-cancellation.html
- Sleak: missing

**F15. Modal only when the interruption is worth it**
- Rule: Use a modal for critical or irreversible warnings, input needed to continue a user-started action, or short wizard steps; never for newsletters or ordinary validation errors.
- Why: Modals interrupt, and overuse trains dismissal.
- Check: Each modal is justified against this list.
- Source: https://www.nngroup.com/articles/modal-nonmodal-dialog/ ; Sleak
- Sleak: covered (references/ux.md)

**F16. Nonmodal for parallel work**
- Rule: Use a drawer or nonmodal panel when users must keep working beside it, and do not let it cover related content.
- Why: Preserves context.
- Check: The main content stays usable while the panel is open.
- Source: https://www.nngroup.com/articles/modal-nonmodal-dialog/
- Sleak: missing

**F17. Modal focus contract**
- Rule: On open move focus inside (initial target per F11 and F24), trap Tab, close on Escape, return focus to the opener, set role=dialog, aria-modal and a title, and contain overscroll.
- Why: Keyboard and screen reader users get lost otherwise.
- Check: Run the five checks by keyboard on each dialog.
- Source: https://www.w3.org/WAI/ARIA/apg/patterns/dialog-modal/ ; https://vercel.com/design/guidelines
- Sleak: partial (references/ux.md, escape route)

**F18. Tooltips are supplements**
- Rule: Never put essential information or errors only in a tooltip; make tooltips open on hover and focus, stay while hovered, close on Escape, and delay only the first one in a group.
- Why: Tooltips are missed and fail keyboard, touch and magnifier users (WCAG 1.4.13).
- Check: Open each tooltip by keyboard, press Escape, move the pointer onto it. It stays until dismissed.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/content-on-hover-or-focus.html ; https://www.nngroup.com/articles/errors-forms-design-guidelines/ ; https://vercel.com/design/guidelines
- Sleak: missing

**F19. disabled versus aria-disabled**
- Rule: Use native disabled when the reason is obvious; use aria-disabled=true when the control must stay focusable and discoverable (menu items, tabs, options).
- Why: The choice decides whether keyboard users can find the control.
- Check: Tab through disabled controls and compare with the rule.
- Source: https://www.w3.org/WAI/ARIA/apg/practices/keyboard-interface/
- Sleak: missing

**F20. Switch versus checkbox**
- Rule: Use a switch only for settings that apply at once; use a checkbox when the change needs a Save or Submit.
- Why: A switch promises an immediate effect.
- Check: Every switch saves without a separate button.
- Source: https://www.nngroup.com/articles/toggle-switch-guidelines/ (editor addition)
- Sleak: missing

**F21. Tabs switch views, not actions**
- Rule: Use tabs only to switch between related views of the same object, keep tab labels short, and show the selected tab clearly.
- Why: Tabs used as actions or steps break expectations.
- Check: No tab triggers a side effect or a save.
- Source: https://www.nngroup.com/articles/tabs-used-right/ (editor addition)
- Sleak: missing

**F22. Prevent double submit on the server**
- Rule: Guard every mutating request with an idempotency key or a server check, not only by disabling the button.
- Why: Client-side guards fail on slow networks and without JavaScript.
- Check: Submit twice fast. One record exists.
- Source: https://design-system.service.gov.uk/components/button/ ; https://vercel.com/design/guidelines
- Sleak: missing

**F23. Prefer native dialog with showModal**
- Rule: Build modal dialogs on <dialog> opened with showModal(), so the rest of the page becomes inert, Escape closes it and it renders in the top layer.
- Why: Hand-built modals often leak focus to the background and break Escape.
- Check: Open each modal. Background elements cannot be focused or clicked. Escape closes it.
- Source: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/dialog
- Sleak: missing

**F24. Dialog initial focus**
- Rule: Put autofocus on the element users act on first in a dialog; if none, focus the close button, or the dialog itself when users only read and dismiss. For destructive dialogs, F11 wins.
- Why: Landing on the first focusable element can put focus on a destructive or irrelevant control.
- Check: Open each dialog by keyboard. Focus lands on the intended element.
- Source: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/dialog
- Sleak: missing

**F25. Stacked dialogs close one at a time**
- Rule: When dialogs stack, Escape closes only the topmost one, and avoid stacking more than two.
- Why: Closing everything on one Escape loses the user's place and unsaved input.
- Check: Open a dialog from a dialog. Escape closes only the second.
- Source: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/dialog
- Sleak: missing

**F26. Inline edit contract**
- Rule: Use inline edit for values that already exist and change often. Enter saves, Escape cancels, keep visible Save and Cancel buttons, style the read and edit views the same, and never put inline edit inside a form.
- Why: Save-on-blur alone is not obvious, and mismatched styles make users unsure what changed.
- Check: Edit each inline field by keyboard: Enter saves, Escape restores the old value, buttons are visible.
- Source: https://atlassian.design/components/inline-edit/usage
- Sleak: missing

**F27. Long inline text stays open on blur**
- Rule: For multi-line inline edits keep the editor open when focus leaves, instead of saving or discarding on blur.
- Why: A stray click must not commit or lose half-written text.
- Check: Type in a multi-line inline field, click elsewhere. The editor stays open with the text.
- Source: https://atlassian.design/components/inline-edit/usage
- Sleak: missing

**F28. Hidden versus disabled by permission**
- Rule: Remove controls a user can never use (role or capability missing, feature cannot work). Show a disabled control only when it can become available, and then state why and how to enable it. Enforce every permission on the server.
- Why: A dead disabled control looks broken, and hiding a reachable option kills discoverability.
- Check: List each disabled control: it has a visible reason and an unlock path. No control is shown to a role that can never use it.
- Source: https://primer.style/product/scenario-patterns/copy ; https://design-system.service.gov.uk/components/button/
- Sleak: partial (references/components.md: avoid disabled buttons and explain instead)

**F29. Copy button contract**
- Rule: Place copy buttons next to the value, label them with what they copy ("Copy branch name"), show a check and "Copied" for about 2 s only after the clipboard write resolves, and announce it through a live region.
- Why: Optimistic "Copied" lies when the write is rejected, and "Copy" alone does not tell screen reader users what was copied.
- Check: Block clipboard permission. No success state shows. A screen reader announces the result.
- Source: https://primer.style/product/scenario-patterns/copy
- Sleak: missing

**F30. Copy failure has a fallback**
- Rule: On a failed copy show an inline error on the button, announce it, and leave the value selectable for manual copy. Remove the button where copying can never work.
- Why: A silent copy failure leads to pasting stale data.
- Check: Force a clipboard rejection. An inline error shows and the value is selectable.
- Source: https://primer.style/product/scenario-patterns/copy
- Sleak: missing

## Part G. States: loading, empty, error, partial, offline and overflow

**G1. Design five states for every data view**
- Rule: Design loading, empty, error, overflow and loaded for every data screen and every data box, plus partial and offline where they apply; design loading first.
- Why: Real data and real networks break screens that only fit the happy path.
- Check: Render each view with no response yet, [], an error, 1 item, 1000 items and a 300-character name.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM (Sajid, five states); https://vercel.com/design/guidelines
- Sleak: partial (references/ux.md, overflow missing)

**G2. Keep the page, swap only the data box (video L1, L6)**
- Rule: While loading keep the sidebar, title, search and labels as they are and swap only the box that holds data; never show a full-page spinner, and do not gray out what is already known.
- Why: Users orient and start acting before data arrives.
- Check: Throttle the network. Headings, nav and the primary action render before slow data.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md
- Sleak: partial (references/ux.md)

**G3. Delay the loader, then hold it (video L2, L3)**
- Rule: Show a spinner or skeleton only after about 300-500 ms, and once shown keep it at least 200-500 ms.
- Why: A loader that flashes for 50 ms looks like flicker. Sources differ (Vercel: delay 150-300, hold 300-500; video: delay about 500, hold about 200); choose one pair as a token.
- Check: Throttle a fast endpoint. No loader appears for responses under the delay; no loader shows for less than the hold.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://vercel.com/design/guidelines
- Sleak: missing

**G4. Pick the loader by wait length (video L4)**
- Rule: Under 1 s show nothing; about 1-10 s use a skeleton or scoped spinner; over 10 s show what it is doing, how far along it is, and a Cancel; for unknown totals name the current item or count.
- Why: The wrong loader flickers or hides whether progress is happening.
- Check: Measure p95 duration per load and match the loader type.
- Source: https://www.nngroup.com/articles/progress-indicators/ ; https://www.nngroup.com/articles/response-times-3-important-limits/ ; https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: partial (references/ux.md)

**G5. No static "Loading…" text**
- Rule: Never use plain static text as the only loading cue; use an animated or progressing indicator, and never a fake percent driven by a timer.
- Why: Static text looks like a frozen app; fake progress erodes trust.
- Check: Grep for loading strings with no animated sibling. No determinate bar is driven by a timer.
- Source: https://www.nngroup.com/articles/progress-indicators/
- Sleak: missing

**G6. Skeleton equals the real layout (video L5)**
- Rule: Build skeletons from the real content: same size, rows, columns and height; never a frame-only or generic bar skeleton.
- Why: Layout shift on arrival causes misclicks; frame-only skeletons look broken.
- Check: Compare skeleton and loaded bounding boxes. CLS during load is near 0.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://www.nngroup.com/articles/skeleton-screens/ ; https://vercel.com/design/guidelines
- Sleak: partial (references/ux.md)

**G7. Skeleton for a page, spinner for a module**
- Rule: Use a skeleton for page-level loads and a spinner or card skeleton for one module.
- Why: Each matches the size of what is loading.
- Check: Page loaders are skeletons. Card loaders are scoped to the card.
- Source: https://www.nngroup.com/articles/skeleton-screens/ ; https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**G8. Refetch keeps the old data (video L8)**
- Rule: On refresh or refetch keep the old data on screen (dimmed or with a small busy cue) until new data arrives; never fall back to a skeleton for data the user already had.
- Why: Blanking known data feels like a regression and loses the user's place.
- Check: Trigger a refetch. The previous data stays visible.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: missing

**G9. Optimistic only for low risk (video L7)**
- Rule: Show low-risk changes (toggle, check, mark done) at once and save in the background; on failure roll back and tell the user; never be optimistic for payments or deletes.
- Why: It feels instant and stays truthful.
- Check: Force a 500 on each optimistic mutation. The UI rolls back with a message.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://vercel.com/design/guidelines
- Sleak: missing

**G10. Do not freeze the page during a save**
- Rule: Do not disable the whole page or modal to show loading; use an in-button loader for short waits or a labeled overlay for 2-10 s.
- Why: Disabling drops keyboard focus to the page start.
- Check: Keyboard-only: submit a form. Focus stays on the button.
- Source: https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md
- Sleak: missing

**G11. Background tasks block little and persist**
- Rule: Show uploads, imports and syncs in a small collapsible widget, let users keep working, and keep the result until the user closes it.
- Why: Users navigate away while the task runs.
- Check: Start a task, navigate away and back. The result is still shown.
- Source: https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md
- Sleak: missing

**G12. Never a blank box**
- Rule: Give every list, table, board and search an explicit empty state.
- Why: Blank space reads as loading, broken or nothing to see.
- Check: Load each view with zero data. A message and a next step show.
- Source: https://www.nngroup.com/articles/empty-state-interface-design/ ; https://refactoringui.com/ ; Sleak
- Sleak: covered (references/ux.md)

**G13. Loading is null, empty is [] (video E5)**
- Rule: Start data as null or undefined (loading) and use [] only when the server said zero; on failure never set [].
- Why: A false empty state ("No items") during loading or after an error is a lie.
- Check: Throttle the network and block the API. No empty-state text renders before a successful empty response.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://www.nngroup.com/articles/empty-state-interface-design/
- Sleak: missing

**G14. Tell the empty reasons apart (video E1)**
- Rule: Use different empty states for first use, no results from search or filter, and all done (all caught up).
- Why: The fix differs: create something, loosen the filter, or nothing to do.
- Check: Trigger each reason and compare the copy and actions.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://shopify.dev/docs/api/app-home/patterns/compositions/empty-state.md
- Sleak: missing

**G15. First-use empty state anatomy (video E2)**
- Rule: Use a 3-4 word headline, one sentence on what goes here and how it gets here, one primary button that does exactly that, and at most one secondary action (such as Learn more).
- Why: The first empty view is the first teaching moment.
- Check: Count actions per empty state. At most 2, one primary.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://shopify.dev/docs/api/app-home/patterns/compositions/empty-state.md ; https://www.nngroup.com/articles/empty-state-interface-design/
- Sleak: partial (references/ux.md)

**G16. No-results state echoes the query (video E3)**
- Rule: Show what the user searched or filtered for, offer a one-click Clear filters, and offer to widen the scope.
- Why: Users need to see why nothing matched and how to fix it.
- Check: Apply a filter that matches nothing. The query is shown and Clear works.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://www.nngroup.com/articles/search-visible-and-simple/
- Sleak: missing

**G17. All-done state feels good (video E4)**
- Rule: When everything is done, say so plainly and let it feel like a small reward.
- Why: A finished queue is a peak moment, not an error.
- Check: Clear the queue. The view says it is complete.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://lawsofux.com/peak-end-rule/
- Sleak: missing

**G18. Error states say what failed and whose fault (video R1)**
- Rule: Never show only "Something went wrong"; say what failed in plain words and whether it was the user, the app or a service.
- Why: Users need to know it was not them and what to do.
- Check: Grep for generic error strings. Each error state names the failure.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://www.nngroup.com/articles/error-message-guidelines/ ; Sleak
- Sleak: covered (references/content-copy.md, references/ux.md)

**G19. Every error state has Try again (video R2)**
- Rule: Give every load error a Try again action (or Refresh, or Contact support); never leave the failed area blank.
- Why: A silent blank gives no recovery path.
- Check: Block each API in DevTools. Every failed area shows an action.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md
- Sleak: missing

**G20. Error ID with a copy button (video R3)**
- Rule: When retry may not help, show an error ID with a copy button for support.
- Why: Support can find the exact failure.
- Check: Server errors render a reference ID and a working copy button.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: missing

**G21. Only break the box that broke (video R4)**
- Rule: When one sub-request fails (one chart, one panel), show the error in that box only and keep the loaded siblings.
- Why: One failure must not hide data that worked.
- Check: Block one endpoint. Only its box shows an error.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: missing

**G22. Partial failure is counted and marked (video R5)**
- Rule: Say how much failed ("1 of 5"), give the failed item its own fix action (Reconnect), and put a persistent marker on that item, not only a toast.
- Why: A toast goes away but the problem stays.
- Check: Fail one of several connections. The count, the item action and a persistent marker all show.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: partial (references/ux.md, partial state named)

**G23. Every screen offers a next step**
- Rule: Give every terminal state (dead end, error, empty, success) a visible next step.
- Why: Dead ends strand users.
- Check: Walk every terminal state. A visible action exists.
- Source: https://vercel.com/design/guidelines ; Sleak
- Sleak: covered (references/content-copy.md)

**G24. Never print undefined, null or NaN (video O1)**
- Rule: Show missing optional values as a fallback icon or image or "Not set", and add only known values in totals.
- Why: Raw nulls look broken and wrong totals mislead.
- Check: Grep rendered text in tests for "undefined", "null", "NaN" and "[object Object]".
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: missing

**G25. Compact large numbers (video O2)**
- Rule: Show exact numbers by default. Use compact forms (1.2K) only in constrained slots (KPI tiles, axis labels, badges) and always expose the exact value in a title or tooltip. Never compact numbers in tables, forms or exports. This rule wins over T14.
- Why: Long numbers squeeze labels in tight slots, but full numbers are unambiguous everywhere else.
- Check: Render 999, 1,000, 1,234,567. Grep compact-number formatter calls: each is in a tile, axis or badge component and sets a title with the exact value.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://styleguide.mailchimp.com/grammar-and-mechanics/
- Sleak: missing

**G26. Long unbroken strings wrap and clamp (video O3)**
- Rule: Let long URLs, domains, IDs and usernames break (overflow-wrap: anywhere) and clamp to 2 lines.
- Why: One long token pushes the layout out of the panel.
- Check: Render a 120-character unbroken string in every text slot.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: missing

**G27. Truncation works in flex (video O4)**
- Rule: Give truncating flex children min-width: 0 so ellipsis works and long names never push siblings out.
- Why: Flex items default to min-width auto and refuse to shrink.
- Check: Long-name test: siblings stay inside the panel and the ellipsis shows, with the full value in a title or tooltip.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: missing

**G29. Offline shows the last good data**
- Rule: When live data is unavailable, show the last snapshot labeled with its time ("Data as of 10:42") instead of blanking.
- Why: Stale data without a label misleads; blank data is useless.
- Check: Cut the network. The snapshot and timestamp appear.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**G30. Retry quietly, then show a banner**
- Rule: On connection loss retry with exponential backoff first, then show a persistent "Offline, reconnecting" banner that clears on reconnect.
- Why: No noise on blips, and real outages are never hidden.
- Check: Drop and restore the network. The banner shows only after retries fail.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**G31. Errors persist by origin**
- Rule: Keep app-level errors in a non-dismissible banner below the header until resolved, keep background-task errors until closed, and give error toasts no timeout.
- Why: Transient error messages are missed.
- Check: Each error type has a persistence rule and passes it.
- Source: https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md
- Sleak: missing

**G32. Zero is data, not empty**
- Rule: Show a measured zero as "0" in metrics and as a zero value in charts, and keep empty states for "no records exist". Show missing measurements as a gap, never as zero.
- Why: Mixing zero, missing and empty tells users the wrong story about their data.
- Check: Seed a metric with value 0 and one with no data. They render differently.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM (null versus []; editor extension to charts)
- Sleak: missing

## Part H. Forms and input

**H1. Visible labels above the field**
- Rule: Give every input a visible label above it, tied with label for/id, and never use a placeholder as the only label.
- Why: Placeholders vanish on input and look pre-filled.
- Check: Each input has an associated label. Clear the placeholder; the purpose is still visible.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/labels-or-instructions.html ; https://www.nngroup.com/articles/form-design-white-space/ ; Sleak
- Sleak: covered (references/ux.md, references/contrast.md)

**H2. Label sits closest to its own field**
- Rule: Place each label closer to its own field than to any other field, and avoid right-aligned labels.
- Why: Proximity shows which label belongs to which field.
- Check: Label-to-field gap is smaller than field-to-next-label gap.
- Source: https://www.nngroup.com/articles/form-design-white-space/ ; Sleak
- Sleak: covered (references/layout-spacing.md)

**H3. One column, small groups**
- Rule: Lay forms out in one column and group fields into sets of about 4-6 with more space between groups than within.
- Why: Short sections feel shorter and scan in one path.
- Check: No ungrouped run of more than 6 fields.
- Source: https://www.nngroup.com/articles/form-design-white-space/ ; Sleak
- Sleak: partial (references/ux.md)

**H4. Ask only what you need**
- Rule: Remove every field you do not strictly need and move optional ones (company, address line 2, promo code) behind a link.
- Why: Field count drives effort and abandonment (Baymard: about 8 checkout fields is achievable).
- Check: Each field has a documented reason.
- Source: https://baymard.com/blog/checkout-flow-average-form-fields ; Sleak
- Sleak: partial (references/ux.md)

**H5. One full-name field**
- Rule: Use one "Full name" field unless the data really needs parts, allow any length and script, and do not force a family name or casing.
- Why: 42% typed the full name into "First name" with split fields, and names differ by culture.
- Check: Test one-word names, hyphens, apostrophes, non-Latin script and 100+ characters.
- Source: https://baymard.com/blog/checkout-flow-average-form-fields ; https://www.w3.org/International/questions/qa-personal-names
- Sleak: missing

**H6. Mark the exception**
- Rule: Mark optional fields with "(optional)"; if a product uses asterisks for required instead, explain the asterisk in text and use one convention everywhere.
- Why: Most fields are required, so marking the exception is quieter.
- Check: One convention per product. Asterisks, if used, have a legend.
- Source: https://design-system.service.gov.uk/patterns/question-pages/ ; https://www.w3.org/WAI/WCAG22/Understanding/labels-or-instructions.html ; Sleak
- Sleak: covered (references/ux.md)

**H7. Show format and rules before the error**
- Rule: State the expected format with an example in a short hint near the field, one sentence, with no links.
- Why: Users should know what to enter before they get it wrong; screen readers read the full hint.
- Check: Formatted fields have a hint under about 15 words with no anchors.
- Source: https://design-system.service.gov.uk/patterns/question-pages/ ; https://www.w3.org/WAI/WCAG22/Understanding/labels-or-instructions.html
- Sleak: partial (references/content-copy.md)

**H8. Right type, inputmode and autocomplete**
- Rule: Set the correct type, inputmode (numeric instead of type=number) and autocomplete token on every field, and turn off spellcheck for emails, codes and usernames.
- Why: Autofill and the right keyboard cut typing (WCAG 1.3.5).
- Check: Lint inputs for autocomplete on name, address, email, phone and card fields.
- Source: https://design-system.service.gov.uk/components/text-input/ ; https://www.w3.org/WAI/WCAG22/Understanding/identify-input-purpose.html ; Sleak
- Sleak: partial (references/ux.md)

**H9. Field width hints the answer**
- Rule: Size inputs to the expected length (postcode narrow, address wide).
- Why: Width tells users what is expected.
- Check: Compare input width with the maximum expected value length.
- Source: https://design-system.service.gov.uk/components/text-input/ ; Sleak
- Sleak: covered (references/ux.md)

**H10. Never block paste or autofill**
- Rule: Allow paste and password managers in every field, including password confirmation and one-time codes.
- Why: Blocked paste forces transcription and fails WCAG 3.3.8.
- Check: Paste into every input. Autofill works on login.
- Source: https://design-system.service.gov.uk/components/text-input/ ; https://www.w3.org/WAI/WCAG22/Understanding/accessible-authentication-minimum.html
- Sleak: missing

**H11. Do not swallow keystrokes**
- Rule: Accept any typed character and explain the rule, and avoid maxlength; state limits in the hint and show a counter.
- Why: Silently rejected characters look like a broken keyboard.
- Check: Type disallowed characters. They appear and trigger an explanation.
- Source: https://vercel.com/design/guidelines
- Sleak: missing

**H12. Busy submit button (video F1)**
- Rule: While submitting, keep the button's width and label, show a spinner inside it, keep focus on it, and ignore further clicks until the server answers.
- Why: Status stays in context and double submits stop.
- Check: Submit on a slow network. Width unchanged, spinner shows, focus kept, second click ignored.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://vercel.com/design/guidelines
- Sleak: partial (references/components.md, loading state)

**H14. Enter and Ctrl/Cmd+Enter**
- Rule: Enter submits a single-input form; in a textarea Enter adds a line and Ctrl/Cmd+Enter submits.
- Why: It matches keyboard expectations.
- Check: Keyboard test each form type.
- Source: https://vercel.com/design/guidelines ; Sleak
- Sleak: covered (references/ux.md)

**H15. Warn before losing unsaved work**
- Rule: Warn before navigation when typed data would be lost, or save it as a draft.
- Why: Losing typed work is costly.
- Check: Edit a field, click a nav link. A warning or a saved draft results.
- Source: https://vercel.com/design/guidelines
- Sleak: missing

**H16. Autosave drafts and survive timeouts**
- Rule: Autosave long forms as drafts and restore entered data after a session expiry or crash.
- Why: Lost work is a major barrier (COGA 4.5.9).
- Check: Let the session expire mid-form and sign in again. The data is restored.
- Source: https://www.w3.org/TR/coga-usable/ (4.5.9); https://www.nngroup.com/articles/mobile-ux/
- Sleak: missing

**H17. Smart defaults, no repeat questions**
- Rule: Pre-fill likely values, never ask for the same information twice in one journey, and offer "same as shipping".
- Why: Defaults prevent slips; redundant entry fails WCAG 3.3.7.
- Check: Map the journey. Each fact is entered once.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/redundant-entry.html ; https://www.nngroup.com/articles/slips/
- Sleak: missing

**H18. Delay account creation**
- Rule: Let users finish the main task first and offer an account at the end with only a password to add.
- Why: Forced sign-up before value causes abandonment.
- Check: The primary flow can be completed as a guest.
- Source: https://baymard.com/blog/checkout-flow-average-form-fields
- Sleak: missing

**H19. Validate late, clear early (video F3, F4)**
- Rule: Do not flag a field on focus or while typing; validate formatted fields on blur and empty required fields on submit; once a field shows an error, re-check on each keystroke and clear it the moment it is fixed.
- Why: Early errors punish normal behavior; stale errors mislead. Sources differ on timing (GOV.UK: submit; NN/g and Baymard: blur); this is the merged default.
- Check: Tab through an empty form: no errors. Fix an error: it clears before blur.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://smashingmagazine.com/2022/09/inline-validation-web-forms-ux/ ; https://baymard.com/blog/inline-form-validation ; https://design-system.service.gov.uk/patterns/validation/
- Sleak: partial (references/ux.md, clear-on-fix missing)

**H20. Flag impossible input at once**
- Rule: Show an error immediately only when the input can never become valid (letters in a digits-only field), and check fixed-length fields at full length.
- Why: Early flags save effort without false alarms.
- Check: List early-validated fields. Each has an unrecoverable rule.
- Source: https://baymard.com/blog/inline-form-validation
- Sleak: missing

**H21. Recheck dependent fields**
- Rule: When a field changes, re-validate the fields that depend on it (confirm email, date ranges) and validate dates as a whole.
- Why: A leftover "does not match" error is misleading.
- Check: Edit the first email after a mismatch. The confirm field updates.
- Source: https://baymard.com/blog/inline-form-validation
- Sleak: missing

**H22. Success cues only for hard fields**
- Rule: Show success cues (check, strength meter, "username available") only where the rule is not obvious.
- Why: Cues reassure without clutter.
- Check: Success cues appear only on complex fields.
- Source: https://www.nngroup.com/articles/errors-forms-design-guidelines/ ; Sleak
- Sleak: covered (references/ux.md)

**H23. The server is the source of truth**
- Rule: Validate on the server always and keep the submit-time error path even when inline checks exist.
- Why: Client checks can be bypassed or fail to load.
- Check: Disable JavaScript and submit bad data. Errors still show.
- Source: https://design-system.service.gov.uk/patterns/validation/
- Sleak: missing

**H24. Summary plus inline, focus moves**
- Rule: On a failed submit show an error summary at the top with links to fields, an inline message at each field, move focus to the summary, and prefix the page title with "Error:".
- Why: Users get an overview and a location; screen readers hear it at once.
- Check: Submit bad data. Focus lands on the summary and the title starts with "Error:".
- Source: https://design-system.service.gov.uk/patterns/validation/ ; Sleak
- Sleak: partial (references/ux.md)

**H25. Same words inline and in summary**
- Rule: Use identical text for a field's inline error and its summary entry, and reuse the field label's key noun.
- Why: Different wording looks like two problems.
- Check: Diff summary strings against inline strings.
- Source: https://design-system.service.gov.uk/components/error-message/
- Sleak: missing

**H26. Keep everything typed (video F2)**
- Rule: On any failed save keep every value (valid and invalid), show the error at the top, and make retry one click.
- Why: Retyping is the worst recovery cost.
- Check: Force an error on a long form. All values remain.
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://design-system.service.gov.uk/components/error-message/ ; Sleak
- Sleak: covered (references/ux.md)

**H27. Errors are never color-only (video F5)**
- Rule: Mark errors with red, an icon, a text message and a border, plus a visually hidden "Error:" prefix; do not animate the text.
- Why: Color-blind and screen reader users need more than a hue.
- Check: Grayscale screenshot shows errors. A screen reader reads "Error:".
- Source: https://www.youtube.com/watch?v=3OxMNHG4usM ; https://design-system.service.gov.uk/components/error-message/ ; https://www.nngroup.com/articles/errors-forms-design-guidelines/
- Sleak: covered (references/ux.md)

**H28. Errors are not tooltips or modals**
- Rule: Show field errors as persistent text under the field, never only in a tooltip and never in a modal.
- Why: Tooltips get missed and modals disrupt.
- Check: No validation error renders in a tooltip or dialog.
- Source: https://www.nngroup.com/articles/errors-forms-design-guidelines/
- Sleak: partial (references/ux.md, not every error is a modal)

**H29. Errors only for fixable problems**
- Rule: Use error messages only for problems the user can fix; for eligibility, permission or capacity, send users to a page that explains the situation.
- Why: A field error cannot fix an ineligible user.
- Check: No eligibility rule appears as a field error.
- Source: https://design-system.service.gov.uk/patterns/validation/
- Sleak: missing

**H30. Forgiving formats (Postel)**
- Rule: Accept spaces, dashes, brackets, case, a typed currency symbol and trailing whitespace, then normalize; never force one rigid pattern.
- Why: Strict formats punish paste, dictation and natural typing.
- Check: Enter phone, date and card numbers in 3-5 formats each. All are accepted.
- Source: https://design-system.service.gov.uk/patterns/validation/ ; https://lawsofux.com/postels-law/ ; https://www.w3.org/TR/coga-usable/ (4.5.8)
- Sleak: missing

**H31. A way past a wrong validator**
- Rule: Let users override a validator they are sure is wrong (an unusual address), or offer an explicit Validate step for complex fields.
- Why: Validators are sometimes wrong.
- Check: Each strict validator has an override or another path.
- Source: https://smashingmagazine.com/2022/09/inline-validation-web-forms-ux/
- Sleak: missing

**H32. Constraints prevent slips**
- Rule: Make impossible input impossible (no return date before departure, no past dates for scheduling) and offer presets for common values.
- Why: Constraints beat error messages.
- Check: Try an invalid combination. The UI does not allow it.
- Source: https://www.nngroup.com/articles/slips/ ; https://www.nngroup.com/articles/ten-usability-heuristics/ (H5)
- Sleak: missing

**H33. Catch likely mistakes before submit**
- Rule: Warn about probable mistakes before submit (the text says "attached" but nothing is attached) and offer "Did you mean" for known values.
- Why: Prevention is cheaper than recovery.
- Check: Top support complaints each have a pre-submit check where feasible.
- Source: https://www.nngroup.com/articles/error-message-guidelines/
- Sleak: missing

**H34. No surprise context change on input**
- Rule: Changing a select, radio or checkbox must not submit, navigate, open a window or move focus unless users were told first.
- Why: Unexpected changes disorient (WCAG 3.2.2).
- Check: Change each control. Nothing submits or navigates.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/on-input.html
- Sleak: missing

**H35. The right control for the choice**
- Rule: Use radios for one of few, checkboxes for many, a select or autocomplete for long lists, and a stepper for small numbers, stacked vertically.
- Why: The control shape tells users how many they can pick.
- Check: Selects with fewer than about 5 options become radios.
- Source: Sleak
- Sleak: covered (references/ux.md)

**H36. One question per page to start**
- Rule: In long transactional flows start with one question per page, with a back link, a specific heading and a Continue button, and keep the browser Back button working.
- Why: Simple pages are easier to complete and announce.
- Check: Press Back at each step. The prior state shows.
- Source: https://design-system.service.gov.uk/patterns/question-pages/ ; Sleak
- Sleak: partial (references/ux.md)

**H37. Wizards only for independent steps**
- Rule: Split a flow into steps only when steps do not depend on each other, and keep things used together on one screen.
- Why: Dependent steps force back-and-forth.
- Check: No step needs an edit to an earlier step to proceed.
- Source: https://www.nngroup.com/articles/progressive-disclosure/
- Sleak: missing

**H38. Honest progress indicator**
- Rule: Show "Step X of Y" only when Y is reliable; test without an indicator first.
- Why: A wrong total misleads.
- Check: The step total is fixed or recalculated honestly.
- Source: https://design-system.service.gov.uk/patterns/question-pages/ ; Sleak
- Sleak: partial (references/ux.md)

**H39. Check answers before commit**
- Rule: Before final submit show a review page with grouped answers, a Change link per item that returns to review, and a button that names the action.
- Why: Users catch mistakes before commitment.
- Check: Edit from review. The user returns to review, not to step 1.
- Source: https://design-system.service.gov.uk/patterns/check-answers/
- Sleak: missing

**H40. Task list for multi-session forms**
- Rule: For long forms done over several sessions, use a task list with verb-led tasks, any-order completion, few statuses, and "Cannot start yet" for blocked tasks.
- Why: Users return over several sessions.
- Check: Statuses are limited to Completed and Incomplete unless research says otherwise.
- Source: https://design-system.service.gov.uk/patterns/complete-multiple-tasks/
- Sleak: missing

**H41. Confirmation page content**
- Rule: End a transaction with a reference number, what happens next and when, contact details, next-step links and a way to keep a record.
- Why: Users need proof and clarity after commitment.
- Check: Checklist every item on the confirmation screen.
- Source: https://design-system.service.gov.uk/patterns/confirmation-pages/
- Sleak: partial (references/ux.md, success state)

**H42. Accessible sign-in**
- Rule: Do not require memory, transcription or puzzles to sign in; allow paste, password managers, passkeys or a magic link, and give CAPTCHA an alternative.
- Why: Cognitive tests block people (WCAG 3.3.8).
- Check: Paste into password and code fields; password managers fill the form.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/accessible-authentication-minimum.html
- Sleak: missing

**H43. Do not over-style inputs**
- Rule: Keep inputs recognizable as inputs, with a border of at least 3:1.
- Why: Stylized inputs are missed.
- Check: Measure input border contrast.
- Source: Sleak; https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html
- Sleak: covered (references/ux.md)

**H44. Typed date input first**
- Rule: Ask for known dates (birth, issue) with typed day, month and year fields. Accept month names and abbreviations, and give an example with a day over 12 and a month under 10 ("27 3 2007").
- Why: Typing is fastest for known dates; accepting month names cut errors sharply in GOV.UK research.
- Check: Enter "jan" and "1" as month. Both are accepted. The hint example meets the day and month rule.
- Source: https://design-system.service.gov.uk/components/date-input/ ; https://design-system.service.gov.uk/patterns/dates/
- Sleak: missing

**H45. Calendar pickers only where they help**
- Rule: Use a calendar only for near-future or recent dates or when the weekday matters, never as the only input, and allow relative entries like "tomorrow".
- Why: Calendars are slow for distant dates and block typing users.
- Check: Every date picker also accepts typed input.
- Source: https://design-system.service.gov.uk/patterns/dates/
- Sleak: missing

**H46. Date errors in priority order**
- Rule: Show only the highest-priority date error (missing, then impossible, then rule such as "must be in the past"), and highlight only the field at fault.
- Why: Several date errors at once confuse users about what to fix first.
- Check: Enter an incomplete impossible date. One message shows, about the missing part.
- Source: https://design-system.service.gov.uk/components/date-input/
- Sleak: missing

**H47. Password field contract**
- Rule: Hide passwords by default with a Show toggle, set autocomplete to new-password or current-password, always allow paste, and never use maxlength on password fields.
- Why: Password managers and pasting must work, and silent truncation creates passwords users cannot reproduce.
- Check: Lint password inputs for the autocomplete value and the absence of maxlength. Paste works.
- Source: https://design-system.service.gov.uk/components/password-input/
- Sleak: missing

**H48. File upload: ask only when critical**
- Rule: Ask for a file only when the service needs it, let users reuse a file already uploaded in the same journey, and state accepted types, size and count limits before selection.
- Why: Uploading is hard on mobile and public devices; limits learned after the fact waste effort.
- Check: Each upload field shows types, size and count limits in the hint.
- Source: https://design-system.service.gov.uk/components/file-upload/
- Sleak: missing

**H49. File upload: visible drop zone plus button**
- Rule: Offer a visible, always-present drop zone together with a Choose file button, and keep it usable by speech-input users.
- Why: Drag-only upload excludes keyboard, touch and speech users.
- Check: Upload a file by button, by drag and by keyboard.
- Source: https://design-system.service.gov.uk/components/file-upload/
- Sleak: missing

**H50. File upload: one message per failure**
- Rule: Give each upload failure its own message: none selected, wrong type, too big, empty, virus, password protected, upload failed (try again), too many files.
- Why: A generic "upload failed" gives no route to fix the file.
- Check: Trigger each failure. Each shows its own message naming the limit.
- Source: https://design-system.service.gov.uk/components/file-upload/
- Sleak: missing

## Part I. Navigation and wayfinding

**I1. Do not hide primary navigation on desktop**
- Rule: Show top-level navigation visibly on desktop, and on mobile show 4 or fewer top-level items as visible links or a tab bar.
- Why: Hidden navigation cut discoverability by over 20% and slowed tasks by at least 39% on desktop.
- Check: No hamburger menu at desktop widths.
- Source: https://www.nngroup.com/articles/hamburger-menus/
- Sleak: missing

**I2. Show where the user is**
- Rule: Mark the current location in navigation (aria-current="page" plus a non-color cue), and keep nav labels identical to destination titles.
- Why: Users keep orientation.
- Check: Every route has exactly one aria-current item, whose label matches the page h1.
- Source: https://www.nngroup.com/articles/ten-usability-heuristics/ ; https://www.w3.org/TR/coga-usable/ (4.2.1); Sleak
- Sleak: partial (references/color.md, one current nav item)

**I3. Breadcrumbs for deep hierarchies**
- Rule: On deep sites show a breadcrumb trail below global nav that ends in the current page unlinked; shorten it on mobile and skip it on shallow sites.
- Why: Users arriving on deep pages need the path up.
- Check: Every crumb except the last links to a real page.
- Source: https://www.nngroup.com/articles/breadcrumbs/
- Sleak: missing

**I4. State lives in the URL**
- Rule: Keep filters, tabs, sort, pagination and open panels in the URL.
- Why: Refresh, share and Back must restore the same view.
- Check: Reload and open a copied URL at each state. Same view.
- Source: https://vercel.com/design/guidelines
- Sleak: missing

**I5. Back restores the previous state**
- Rule: Keep Back working after overlays and in-page steps (including the former Q12 clause), and restore scroll position, selection and input.
- Why: Broken Back breaks users' mental model.
- Check: Open an overlay and press Back. Open an item deep in a list and press Back. Position is kept.
- Source: https://www.nngroup.com/articles/mental-models/ ; https://www.nngroup.com/articles/infinite-scrolling-tips/ ; Sleak
- Sleak: covered (references/ux.md)

**I6. Page title, h1 and skip link**
- Rule: Update the document title on every route, give each page one descriptive h1 that states its purpose, and add a skip-to-content link.
- Why: Orientation for tabs, history and assistive tech.
- Check: Title changes per route. One h1 per page. The first Tab shows a skip link.
- Source: https://vercel.com/design/guidelines ; https://www.w3.org/TR/coga-usable/ (4.2.1); Sleak
- Sleak: partial (references/accessibility.md)

**I7. Labels carry information scent**
- Rule: Write nav and link labels that predict the content behind them, using users' words, not internal names.
- Why: Users follow the label that smells most like their goal.
- Check: Tree test: users pick the right top-level item for 80% or more of tasks.
- Source: https://www.nngroup.com/articles/information-scent/ (editor addition); https://www.nngroup.com/articles/ten-usability-heuristics/ (H2)
- Sleak: missing

**I8. Test the structure before the screens**
- Rule: Build information architecture from card sorting and validate it with a tree test before drawing screens.
- Why: Structure errors are expensive after the UI exists.
- Check: A tree-test report exists for the main navigation.
- Source: https://www.nngroup.com/articles/tree-testing/ (editor addition); https://www.nngroup.com/articles/mental-models/
- Sleak: missing

**I9. Important items at the ends**
- Rule: Place the most important nav items first and last, and less important ones in the middle.
- Why: People remember first and last items best (serial position).
- Check: Key items sit at the ends of nav bars and menus.
- Source: https://lawsofux.com/serial-position-effect/
- Sleak: missing

**I10. One route to each secondary option**
- Rule: Give each advanced option one clear route; if more routes exist, label them all the same.
- Why: Duplicate routes add clutter and doubt.
- Check: Each advanced option is reachable by one primary path.
- Source: https://www.nngroup.com/articles/progressive-disclosure/
- Sleak: missing

**I11. Help sits in the same place**
- Rule: Put help (contact, chat, FAQ) in the same relative position on every page, and make it reachable from every step of a task.
- Why: Users who struggle need to find help fast (WCAG 3.2.6, COGA 4.8).
- Check: Compare help link position across page templates.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/consistent-help.html ; https://www.w3.org/TR/coga-usable/
- Sleak: missing

**I12. Self-sufficient screens**
- Rule: Do not make users leave the flow to find information they need to finish it.
- Why: Users see one window at a time, and copying between apps adds errors.
- Check: No task step needs data from another app or page.
- Source: https://www.nngroup.com/articles/mobile-ux/
- Sleak: missing

**I13. The active account or workspace is always visible**
- Rule: Show the active account, channel or workspace in the app shell at all times and again on any page that changes shared settings. Hide the switch control when the user has only one.
- Why: Acting in the wrong tenant (posting, deleting, billing) is a severe, silent error.
- Check: Every route shows the active workspace name in the shell. Settings pages repeat it next to the title.
- Source: https://www.sap.com/design-system/btp/dna-design/layouts/workspaces/usage (the page returned 403 to the fetch; verify before adding to Sleak)
- Sleak: missing

**I14. Destructive and outward actions name the tenant**
- Rule: Name the target workspace or channel in the confirmation of every destructive or outward action ("Delete 3 commands from channel X").
- Why: Users who manage several accounts confirm on autopilot unless the target is in the words.
- Check: Confirmation copy for delete, publish and send includes the workspace name.
- Source: https://www.nngroup.com/articles/confirmation-dialog/ (the consequence must be specific; combined with I13)
- Sleak: missing

## Part J. Search, filter, tables and data

**J1. Search is visible and simple**
- Rule: Where search matters, put a visible search box in the same place on every page, wide enough for a typical query (about 27 characters).
- Why: Users scan for a box, not an icon.
- Check: Search is present on all routes of a content-heavy product.
- Source: https://www.nngroup.com/articles/search-visible-and-simple/
- Sleak: missing

**J2. Search everything by default**
- Rule: Default search scope to the whole product, state a narrow scope on the results page, and offer one-click widening.
- Why: Users overlook scope selectors.
- Check: Scoped results show the scope and a "Search everywhere" action.
- Source: https://www.nngroup.com/articles/search-visible-and-simple/
- Sleak: missing

**J3. Autocomplete limits and keys**
- Rule: Show up to about 10 suggestions on desktop and 4-8 on mobile, emphasize the predicted part, support arrows with looping and Enter, and avoid inner scrollbars.
- Why: Most users pick from the first few.
- Check: Keyboard through suggestions. Count shown items.
- Source: https://baymard.com/blog/autocomplete-design
- Sleak: missing

**J4. Clear filter categories**
- Rule: Use specific, mutually exclusive filter categories, general ones first, values in logical order (numbers by size, names A-Z), and cover the filters users need.
- Why: Vague or missing filters drive users away.
- Check: Review facets against search logs.
- Source: https://www.nngroup.com/articles/filter-categories-values/
- Sleak: missing

**J5. Filters apply to the whole set**
- Rule: Apply filter and sort to the full result set, not the current page, and return to page 1.
- Why: Page-local filters mislead.
- Check: Filter on page 3. The result starts at page 1 of the filtered set.
- Source: https://design-system.service.gov.uk/components/pagination/
- Sleak: missing

**J6. Applied filters are visible and removable**
- Rule: Show active filters as removable chips with a Clear all, and show the result count.
- Why: Hidden filters make data look missing.
- Check: With filters active, chips and a count are visible above results.
- Source: https://www.nngroup.com/articles/filter-categories-values/ ; https://shopify.dev/docs/api/app-home/patterns/compositions/empty-state.md
- Sleak: missing

**J7. Sticky headers and first column**
- Rule: Make column headers sticky in tables taller than the screen and the row-header column sticky on horizontal scroll.
- Why: Users lose context when headers scroll away.
- Check: Scroll a long and a wide table. Headers stay.
- Source: https://www.nngroup.com/articles/mobile-tables/
- Sleak: missing

**J8. Users choose the columns**
- Rule: Offer column show and hide, and let users compare items side by side in one view.
- Why: Comparing from memory is hard.
- Check: A column picker exists on wide tables.
- Source: https://www.nngroup.com/articles/mobile-tables/ ; https://lawsofux.com/choice-overload/
- Sleak: missing

**J9. Signal hidden columns**
- Rule: Show a cut-off column or scroll shadow when more columns exist, and minimize horizontal scrolling.
- Why: Users miss content they cannot see.
- Check: At narrow widths a cut-off cue is visible.
- Source: https://www.nngroup.com/articles/mobile-tables/
- Sleak: missing

**J10. Number columns align right**
- Rule: Right-align numeric columns and their headers, use tabular figures, and keep units in the header.
- Why: Digits then line up by place value.
- Check: Numeric cells compute text-align: end and tabular-nums.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/font-variant-numeric (editor addition)
- Sleak: missing

**J11. Sort state is visible and announced**
- Rule: Show the sort column and direction with an icon and aria-sort, and make headers sortable by keyboard.
- Why: Users and screen readers need to know the order.
- Check: The sorted header has aria-sort and a direction icon.
- Source: https://www.w3.org/WAI/ARIA/apg/patterns/table/examples/sortable-table/ (editor addition)
- Sleak: missing

**J12. Table semantics**
- Rule: Use real table markup with th and scope, and inset row hairlines to the component.
- Why: Screen readers navigate tables by headers.
- Check: Data tables contain th with scope.
- Source: Sleak
- Sleak: covered (references/accessibility.md, references/layout-spacing.md)

**J13. Bulk actions are explicit**
- Rule: Show a selection count and a batch action bar when rows are selected, say whether "select all" means this page or all results, and offer undo for bulk changes.
- Why: Bulk actions multiply the cost of mistakes.
- Check: Select all, then read the bar: it states the scope and the count.
- Source: https://carbondesignsystem.com/components/data-table/usage/ (editor addition)
- Sleak: missing

**J14. Density modes**
- Rule: Offer compact and comfortable row heights for data-heavy views, built from the same spacing tokens, and remember the choice.
- Why: Experts want density; new users want air.
- Check: The density setting changes row height through tokens only.
- Source: https://carbondesignsystem.com/components/data-table/usage/ (editor addition)
- Sleak: missing

**J15. Virtualize long lists**
- Rule: Virtualize lists of more than a few hundred rows or use content-visibility: auto.
- Why: Rendering thousands of rows is slow.
- Check: Profile a 10,000-row list. Scrolling stays under 16 ms per frame.
- Source: https://vercel.com/design/guidelines
- Sleak: missing

**J16. Pick pagination by task**
- Rule: Use infinite scroll only for flat browsing with no goal; use pagination or Load more when users find, compare or return to items, or when the footer matters.
- Why: Infinite scroll hides the footer, loses place and fails keyboard users.
- Check: Each list records its pattern and the user goal.
- Source: https://www.nngroup.com/articles/infinite-scrolling-tips/
- Sleak: missing

**J17. Pagination details**
- Rule: Hide the pager for one page, show "page X of Y" in the title, use ellipses for gaps, and send invalid pages to page 1.
- Why: Pagination adds cost only when it helps.
- Check: Single-page lists show no pager.
- Source: https://design-system.service.gov.uk/components/pagination/
- Sleak: missing

**J18. Load more shows counts and keeps position**
- Rule: Show "Showing 40 of 312" with Load more, and keep scroll position on Back.
- Why: Users need to know how much is left and not lose their place.
- Check: Load more twice, open an item, press Back. Position and count are kept.
- Source: https://www.nngroup.com/articles/infinite-scrolling-tips/
- Sleak: missing

**J19. Tri-state select-all**
- Rule: Give the header select-all checkbox three states (unchecked, checked, indeterminate when some rows are selected).
- Why: Users must see that a partial selection exists.
- Check: Select one row. The header checkbox shows indeterminate and aria-checked=mixed.
- Source: https://carbondesignsystem.com/components/data-table/usage/
- Sleak: missing

**J20. Batch mode replaces row actions**
- Rule: When rows are selected, show the batch action bar at the top of the table, disable row-level action menus, and exit batch mode on Cancel or when all rows are deselected.
- Why: Row actions during batch mode make it unclear whether an action hits one row or all selected rows.
- Check: Select two rows. Row menus are disabled. Deselect all: the bar disappears.
- Source: https://carbondesignsystem.com/components/data-table/usage/
- Sleak: missing

**J21. Row actions: inline under three, else overflow**
- Rule: Show row actions as inline icon buttons when a row has fewer than three actions; otherwise put them in one overflow menu per row.
- Why: Few actions should be visible at a glance; many actions crowd every row.
- Check: Count actions per row type. Under 3 inline, 3 or more in an overflow menu.
- Source: https://carbondesignsystem.com/components/data-table/usage/
- Sleak: missing

**J22. Table toolbar holds global actions only**
- Rule: Keep the table toolbar for table-wide actions (settings, complex filters, export), at most five, with the rest in an overflow, and match its height to the row height.
- Why: Mixing row and table actions in one bar blurs scope.
- Check: The toolbar has 5 or fewer actions and none act on a single row.
- Source: https://carbondesignsystem.com/components/data-table/usage/
- Sleak: missing

**J23. Keyboard multi-select model**
- Rule: In multi-select lists and grids support Shift+Arrow to extend, Shift+Space to select a range from the last selected item, and Ctrl/Cmd+A to select all, and pick one selection model per product.
- Why: Range selection by keyboard is expected and is the only efficient path for keyboard users.
- Check: In each multi-select list, perform range select and select all by keyboard only.
- Source: https://www.w3.org/WAI/ARIA/apg/patterns/listbox/
- Sleak: missing

## Part K. Feedback, notifications, recovery and real-time

**K1. Acknowledge every action**
- Rule: Give every action a visible response proportional to its weight: a state change for small actions, a progress cue for long ones, and show the change on the object itself.
- Why: Without feedback users repeat actions or assume failure.
- Check: Click every control on a throttled network. Each shows a change within 100 ms.
- Source: https://www.nngroup.com/articles/visibility-system-status/ ; https://www.cs.umd.edu/users/ben/goldenrules.html (rule 3); Sleak
- Sleak: partial (references/ux.md)

**K2. Response-time limits**
- Rule: Treat 0.1 s as instant, show a busy cue past 1 s, show percent-done and Cancel past 10 s, and give first feedback within 400 ms (Doherty).
- Why: These limits come from human perception.
- Check: Measure input-to-first-feedback per action at p75.
- Source: https://www.nngroup.com/articles/response-times-3-important-limits/ ; https://lawsofux.com/doherty-threshold/
- Sleak: partial (references/ux.md, 100 ms)

**K3. Feedback where the eye is**
- Rule: Put the status cue where the user just acted (in the button, in the region that loads), not in a far corner.
- Why: Eye-tracking shows users miss distant cues.
- Check: Each feedback message appears within the triggering control or region.
- Source: https://www.nngroup.com/articles/visibility-system-status/ ; https://nngroup.com/articles/indicators-validations-notifications
- Sleak: missing

**K4. Never change state silently**
- Rule: When an outside event changes something the user cares about (item sold out, price changed, session ending), tell them and let them decide.
- Why: Silent changes break trust and control.
- Check: List server-driven state changes. Each has a visible explanation.
- Source: https://www.nngroup.com/articles/visibility-system-status/
- Sleak: missing

**K5. Status messages reach screen readers**
- Rule: Announce status (saved, results count, progress) through role=status and urgent errors through role=alert, without moving focus, and do not use alert for routine updates.
- Why: Visual-only status leaves screen reader users blind (WCAG 4.1.3).
- Check: With a screen reader, run each async action. Each message is announced once.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/status-messages.html ; Sleak
- Sleak: partial (references/accessibility.md, live region)

**K6. Pick the message type by cause**
- Rule: Use validation for user input problems, an indicator for an element's state, and a notification for system events; pick banner, section message, inline message, toast or modal by severity.
- Why: Each type has its own persistence, placement and urgency.
- Check: Each message maps to one type and one component.
- Source: https://nngroup.com/articles/indicators-validations-notifications ; https://atlassian.design/foundations/content/designing-messages
- Sleak: partial (references/ux.md)

**K7. Toasts are passive**
- Rule: Use toasts only for passive confirmations, keep them short and closable, about 5-8 s (longer for screen readers), with at most an Undo action and no promotions. Pause a toast's timer while it has hover or focus, and make any action in a toast (such as Undo) also reachable somewhere persistent (history, row menu or banner).
- Why: Toasts disappear and get missed (Wix measured 0.8% clicks on toast buttons). A disappearing toast is a time limit under WCAG 2.2.1 (Level A), and slow readers and screen reader users lose the only route to Undo.
- Check: No toast carries a required action or a critical error. Hover and focus a toast: it does not close. Wait for it to close: the action is still available elsewhere.
- Source: https://nngroup.com/articles/indicators-validations-notifications ; https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md ; Sleak
- Sleak: partial (references/motion.md, references/ux.md)

**K8. One banner per page**
- Rule: Show at most one banner per page, before the h1, never for validation errors and never together with an error summary.
- Why: Overused banners become invisible.
- Check: Count banners per view.
- Source: https://design-system.service.gov.uk/components/notification-banner/
- Sleak: missing

**K9. Autosave status lives in the layout**
- Rule: After the first autosave confirm once, then show a persistent save state in the header ("Saved 2 min ago"); do not autosave changes that go live without an explicit Publish.
- Why: Repeated toasts are noise, and live changes need intent.
- Check: Autosave pages show a header save state.
- Source: https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md
- Sleak: missing

**K10. Prefer undo over confirm**
- Rule: Offer undo or soft delete for destructive actions and confirm only when undo is impossible.
- Why: Users click through confirmations on autopilot; undo removes anxiety.
- Check: Each delete has undo, soft delete or a justified confirm.
- Source: https://www.nngroup.com/articles/confirmation-dialog/ ; https://www.cs.umd.edu/users/ben/goldenrules.html (rule 6); Sleak
- Sleak: covered (references/ux.md)

**K11. Confirmations are specific**
- Rule: Name the item and the consequence, and label buttons with outcomes ("Delete file" / "Keep file"). Default focus follows F11.
- Why: "Are you sure?" with Yes/No gives nothing to verify.
- Check: Dialog text contains the item name. Buttons are not Yes/No/OK.
- Source: https://www.nngroup.com/articles/confirmation-dialog/ ; Sleak
- Sleak: covered (references/ux.md)

**K12. Friction scales with danger**
- Rule: Confirm only serious or irreversible actions, use type-to-confirm only for rare worst cases, and show red only at the point of no return.
- Why: Frequent heavy friction becomes automatic and stops protecting.
- Check: List all confirms. Type-to-confirm exists only on the rarest destructive actions.
- Source: https://www.nngroup.com/articles/confirmation-dialog/ ; Sleak
- Sleak: covered (references/ux.md)

**K13. Money and data changes are safe**
- Rule: Make every submission that commits money, a legal agreement, or a change or deletion of user data reversible, checked, or confirmed.
- Why: WCAG 3.3.4 requires at least one.
- Check: Tag each such flow with which of the three it meets.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/error-prevention-legal-financial-data.html
- Sleak: partial (references/ux.md)

**K14. Emergency exit everywhere**
- Rule: Give every flow, modal and state a clearly labeled Cancel, Close or Back.
- Why: Users act by mistake and need a quick way out.
- Check: Each modal and wizard step has a visible exit.
- Source: https://www.nngroup.com/articles/ten-usability-heuristics/ (H3); Sleak
- Sleak: covered (references/ux.md)

**K15. Close the loop**
- Rule: End every multi-step task with an explicit completion state.
- Why: Closure tells users they can move on.
- Check: Each flow ends on a success screen or message.
- Source: https://www.cs.umd.edu/users/ben/goldenrules.html (rule 4)
- Sleak: partial (references/ux.md)

**K16. Delay only to add trust**
- Rule: Add an artificial delay only when it makes a weighty result feel trustworthy (a security scan), never to hide slowness, and keep it short.
- Why: Instant results on weighty tasks can feel fake.
- Check: Each intentional delay has a written purpose.
- Source: https://lawsofux.com/doherty-threshold/
- Sleak: missing

**K17. Show data freshness**
- Rule: Show last-updated time, sync status and a manual refresh on live data, with plain labels Live, Stale and Paused.
- Why: Users assume numbers are current.
- Check: Kill the socket. The UI shows Stale within seconds.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**K18. Pace live updates and let users pause**
- Rule: Refresh each metric at its real rate of change, stagger updates, and offer pause or a snapshot on every auto-updating area.
- Why: Constant motion strains users and blocks reading (WCAG 2.2.2).
- Check: Each live panel has a pause control and no all-at-once repaint.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/ ; https://www.w3.org/WAI/WCAG22/Understanding/pause-stop-hide.html
- Sleak: missing

**K19. Do not move what the user is about to click**
- Rule: Never reorder or insert rows under the pointer or the reading position; queue updates and show "3 new items".
- Why: Jumping lists cause misclicks and lost place.
- Check: Insert rows while hovering a row. The target does not move.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/ ; https://www.w3.org/TR/coga-usable/ (4.5.1)
- Sleak: missing

**K20. Alerts explain themselves**
- Rule: Give each alert its trigger, why it fired, whether action is needed and a non-color cue.
- Why: Unexplained alerts get ignored.
- Check: Each alert shows a reason, a severity icon or word, and an action.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**K21. One change at a time**
- Rule: Avoid several competing changes at once and give a clear cue for a major change.
- Why: Change blindness hides changes when attention is limited.
- Check: Trigger an update. One region changes, with a cue.
- Source: https://lawsofux.com/selective-attention/
- Sleak: missing

**K22. Notification restraint**
- Rule: Send notifications only for things users care about, let users choose channels and frequency, and batch low-priority items.
- Why: Notification fatigue makes users turn everything off.
- Check: A notification settings page exists with per-type controls.
- Source: https://developer.apple.com/design/human-interface-guidelines/managing-notifications (editor addition); Sleak
- Sleak: partial (references/ux.md, restrain notifications)

**K23. Users stay in control**
- Rule: Do not auto-submit, auto-advance or move content without a user action.
- Why: Surprise changes make users feel unable to get the result they want.
- Check: No content moves or submits without input.
- Source: https://www.cs.umd.edu/users/ben/goldenrules.html (rule 7)
- Sleak: missing

**K24. Never silently overwrite a concurrent edit**
- Rule: Send writes as conditional requests (If-Match with the version the user loaded). On a conflict (412) show what changed and let the user merge, reload or overwrite on purpose.
- Why: Last-write-wins silently destroys another person's work (the lost update problem).
- Check: Edit the same record in two tabs and save both. The second save shows a conflict, not a silent overwrite.
- Source: https://www.rfc-editor.org/rfc/rfc9110.html#name-if-match
- Sleak: missing

**K25. Show presence where it matters**
- Rule: When several people can edit the same object, show who is here as an avatar stack in the object header and mark the field or element each person is editing. Collapse the stack into a list when it gets crowded.
- Why: Users avoid overlapping edits only if they can see them.
- Check: Open the same item as two users. Each sees the other in the header and next to the field being edited.
- Source: https://ckeditor.com/docs/ckeditor5/latest/features/collaboration/real-time-collaboration/users-in-real-time-collaboration.html ; https://directus.io/docs/guides/content/collaborative-editing/usage
- Sleak: missing

**K26. Notification urgency is honest**
- Rule: Give each notification type a fixed urgency level (passive, active, time-sensitive, critical) that matches its real impact. Use time-sensitive only for events happening now or within the hour.
- Why: Overstated urgency teaches users to ignore or switch off notifications.
- Check: A notification registry lists each type with its level and reason. No marketing or digest item is time-sensitive.
- Source: https://developer.apple.com/design/human-interface-guidelines/managing-notifications
- Sleak: missing

**K27. No promotional notifications without opt-in**
- Rule: Send marketing or promotional notifications only after an explicit opt-in, and give an in-app settings screen to change the choice at any time.
- Why: Unrequested promotion is the fastest route to users muting the whole channel.
- Check: Promotional types default off. The settings screen toggles each type.
- Source: https://developer.apple.com/design/human-interface-guidelines/managing-notifications
- Sleak: missing

## Part L. Motion

**L1. Motion needs a purpose**
- Rule: Ship an animation only if it orients, gives feedback or shows continuity, and name that purpose in its spec.
- Why: Decorative motion costs attention.
- Check: Each animation has a spec row with its purpose.
- Source: https://www.nngroup.com/articles/animation-duration/ ; Sleak
- Sleak: covered (references/motion.md)

**L2. Frequency gate**
- Rule: Give actions seen 100+ times a day no animation, tens a day 100-150 ms color or opacity, occasional ones 150-250 ms, and rare ones a delight budget.
- Why: Repeated long motion becomes friction.
- Check: Hot-path motion (rows, hover, toggles) is 150 ms or less.
- Source: Sleak; https://www.nngroup.com/articles/animation-duration/
- Sleak: covered (references/motion.md)

**L3. Durations in range**
- Rule: Keep UI motion between 100 and 300 ms (press 100-160, tooltip 125-200, dropdown 150-250, modal 200-300) with 500 ms as the hard ceiling.
- Why: The shortest non-jarring time wins.
- Check: Grep durations. None above 500 ms without a written reason.
- Source: https://www.nngroup.com/articles/animation-duration/ ; Sleak
- Sleak: covered (references/motion.md)

**L4. Named duration and easing tokens**
- Rule: Take durations and easings from a token scale (for example 50-400 ms in 50 ms steps, plus named curves), never raw values.
- Why: A shared scale keeps motion coherent.
- Check: No raw ms or cubic-bezier values in components.
- Source: https://raw.githubusercontent.com/material-components/material-components-android/master/docs/theming/Motion.md ; Sleak
- Sleak: partial (references/motion.md)

**L5. Exit faster than enter**
- Rule: Make exits shorter than entrances (for example 300 ms in, 200 ms out).
- Why: Exits should get out of the way.
- Check: Paired tokens have exit shorter than enter.
- Source: https://www.nngroup.com/articles/animation-duration/
- Sleak: missing

**L6. Duration grows with distance**
- Rule: Use longer durations for larger surfaces and longer travel, and shorter on desktop (about 150-200 ms) than on mobile (about 300 ms).
- Why: Larger travel needs more time to read as natural; pointer users expect speed.
- Check: Large-surface tokens are longer than small-control tokens; tokens are keyed by form factor.
- Source: https://raw.githubusercontent.com/material-components/material-components-android/master/docs/theming/Motion.md ; https://m1.material.io/motion/duration-easing.html
- Sleak: missing

**L7. Easing by direction**
- Rule: Use ease-out for elements entering and for feedback, ease-in-out for movement on screen, and never linear for position.
- Why: Fast-then-settle feels responsive. Sources differ on exits: NN/g and Material use ease-in for exits, Sleak forbids ease-in on UI; resolve this in Sleak.
- Check: Easing tokens per direction; hover and press use ease-out.
- Source: https://www.nngroup.com/articles/animation-duration/ ; https://learn.microsoft.com/en-us/windows/apps/design/motion/timing-and-easing ; Sleak
- Sleak: partial (references/motion.md)

**L8. Transform and opacity only**
- Rule: Animate transform and opacity only, never top, left, width, height or box-shadow, and never transition: all.
- Why: Composited properties avoid layout work and do not count toward CLS.
- Check: Grep transitions and keyframes for layout properties.
- Source: https://web.dev/articles/optimize-cls ; Sleak
- Sleak: covered (references/motion.md)

**L9. No scale from zero**
- Rule: Enter from scale 0.95-0.97 plus opacity, and set transform-origin at the trigger for popovers.
- Why: Scale from 0 looks cartoonish and disconnects from the trigger.
- Check: Grep for scale(0).
- Source: Sleak
- Sleak: covered (references/motion.md)

**L10. Watch mass opacity**
- Rule: Avoid fading many elements at once.
- Why: Mass opacity changes are expensive to render.
- Check: Profile pages that fade many nodes together.
- Source: https://www.nngroup.com/articles/animation-duration/
- Sleak: missing

**L11. Time-based, not frame-based**
- Rule: Drive animation by elapsed time, not frame count.
- Why: Frame-based speed changes with hardware.
- Check: JS animations use requestAnimationFrame deltas.
- Source: https://developer.mozilla.org/en-US/docs/Web/API/Window/requestAnimationFrame (the callback receives a timestamp; compute progress from it)
- Sleak: missing

**L12. Arcs for long moves**
- Rule: Use arced paths for large diagonal moves.
- Why: Natural objects move in arcs.
- Check: Review large travel animations.
- Source: https://www.nngroup.com/articles/animation-duration/
- Sleak: missing

**L13. Delay hover previews, not hover feedback**
- Rule: Delay hover-triggered previews and cards slightly, but keep button hover feedback instant.
- Why: Instant previews flood the screen as the pointer crosses it.
- Check: Hover cards have a delay; buttons do not.
- Source: https://www.nngroup.com/articles/animation-duration/
- Sleak: missing

**L14. Reduced motion**
- Rule: Under prefers-reduced-motion replace scale, slide, zoom and parallax with fades or nothing, and offer an in-app motion setting.
- Why: Motion triggers dizziness and nausea for vestibular users. WCAG 2.3.3 Animation from Interactions is Level AAA, so honoring prefers-reduced-motion is a Sleak requirement above the AA floor (O1).
- Check: Emulate reduce. No transforms or parallax remain except essential ones.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/@media/prefers-reduced-motion ; https://www.w3.org/WAI/WCAG22/Understanding/animation-from-interactions.html ; Sleak
- Sleak: covered (references/motion.md)

**L15. No parallax or scroll-jacking**
- Rule: Do not ship parallax or scroll-linked effects unless reduced motion turns them off; never take over the scroll speed.
- Why: Vestibular discomfort and lost control.
- Check: Scroll-linked effects are gated by the reduced-motion query.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/animation-from-interactions.html
- Sleak: missing

**L16. No more than three flashes a second**
- Rule: Never flash content more than 3 times in any second.
- Why: Flashing can trigger seizures (WCAG 2.3.1).
- Check: Run a flash analyzer on animations and video.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html
- Sleak: missing

**L17. Pause anything that moves on its own**
- Rule: Give a pause, stop or hide control to any auto-playing motion that lasts over 5 s (carousels, tickers, loops).
- Why: Moving content distracts and blocks reading (WCAG 2.2.2).
- Check: Every carousel and loop has a visible pause.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/pause-stop-hide.html
- Sleak: missing

**L18. Live value animation**
- Rule: Animate changed values in 200-400 ms with a soft pulse, chart transitions in 300-600 ms, and keep feedback at 100-150 ms.
- Why: Subtle motion flags a change without distraction.
- Check: Live-update animations fall in range and honor reduced motion.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**L19. Motion is never the only feedback**
- Rule: Pair every animated signal with a static cue (text, icon, state).
- Why: Reduced-motion and screen reader users miss motion.
- Check: Disable animations. Every state change is still visible.
- Source: Sleak
- Sleak: covered (references/motion.md)

**L20. Springs and stagger are scarce**
- Rule: Use at most one spring or expressive hover per view (bounce 0-0.3), stagger only on first view (30-80 ms), and do not animate keyboard-initiated actions.
- Why: Repeated expressive motion becomes noise.
- Check: Count springs per view. More than 2 is High.
- Source: Sleak
- Sleak: covered (references/motion.md)

## Part M. Performance as UX

**M1. Direct manipulation under 100 ms**
- Rule: Show the result of select, toggle, sort and drag within 100 ms, and handle input events within 50 ms (RAIL).
- Why: Under 0.1 s users feel they act on the data themselves.
- Check: Trace click-to-paint for these handlers.
- Source: https://www.nngroup.com/articles/response-times-3-important-limits/ ; https://web.dev/articles/rail
- Sleak: partial (references/ux.md)

**M2. Frame budget**
- Rule: Keep script work per animation frame at 10 ms or less.
- Why: The browser needs about 6 ms of the 16 ms frame to render.
- Check: Trace animations. No frame script over 10 ms.
- Source: https://web.dev/articles/rail
- Sleak: missing

**M3. Break up long tasks**
- Rule: Keep main-thread tasks under 50 ms, yield (scheduler.yield), do the visible update first and defer analytics and saves.
- Why: Long tasks delay input.
- Check: No task over 50 ms around interactions.
- Source: https://web.dev/articles/optimize-long-tasks ; https://web.dev/articles/rail
- Sleak: missing

**M4. Core Web Vitals at p75**
- Rule: Keep LCP at 2.5 s or less, INP at 200 ms or less and CLS at 0.1 or less at the 75th percentile, for mobile and desktop separately, from field data.
- Why: Lab runs miss real devices and networks.
- Check: RUM dashboard with web-vitals, segmented by device.
- Source: https://web.dev/articles/vitals ; https://web.dev/articles/lcp ; https://web.dev/articles/inp
- Sleak: missing

**M5. Reserve space for everything late**
- Rule: Give images and video width and height or aspect-ratio, reserve min-height for embeds and late blocks, and never insert content above what the user is reading.
- Why: Late insertion pushes content and causes misclicks.
- Check: Throttle the network. No visible shift when late blocks arrive. Lint img and video for dimensions.
- Source: https://web.dev/articles/optimize-cls ; Sleak
- Sleak: partial (references/ux.md, reserve space)

**M6. Fonts must not reflow**
- Rule: Use font-display: optional or a metric-matched fallback (size-adjust, ascent and descent overrides), and preload critical fonts.
- Why: Font swaps shift text.
- Check: A throttled load shows no reflow when fonts arrive.
- Source: https://web.dev/articles/optimize-cls
- Sleak: missing

**M7. Do not lazy-load the hero**
- Rule: Never lazy-load the likely LCP image; give it fetchpriority=high (one or two images at most).
- Why: Lazy-loading delays the main paint.
- Check: The LCP element has no loading=lazy.
- Source: https://web.dev/articles/optimize-lcp
- Sleak: missing

**M8. Fast writes**
- Rule: Aim for POST, PATCH and DELETE to finish under 500 ms at p95.
- Why: Slower writes need extra feedback and feel laggy.
- Check: Track p95 latency on mutating endpoints.
- Source: https://vercel.com/design/guidelines
- Sleak: missing

**M9. Back is instant**
- Rule: Keep pages eligible for the back/forward cache.
- Why: Back then restores at once with no reload shifts.
- Check: The DevTools back/forward cache test passes.
- Source: https://web.dev/articles/optimize-cls
- Sleak: missing

**M10. Design for weak networks**
- Rule: Test key flows on throttled 3G, cut page loads per task, and keep pages light.
- Why: Each load on a weak network is slow.
- Check: Count loads per task on a throttled run.
- Source: https://www.nngroup.com/articles/mobile-ux/
- Sleak: missing

**M11. Offline storage fits the data**
- Rule: Cache the app shell in Cache Storage and user data in IndexedDB, and treat quota as shared per origin.
- Why: The wrong store gets evicted or does not fit the data.
- Check: Offline test: the shell loads from cache and data from IndexedDB.
- Source: https://web.dev/learn/pwa/offline-data
- Sleak: missing

**M12. Prefetch on intent**
- Rule: Prefetch or prerender the likely next page on hover, focus or viewport entry.
- Why: Navigation then feels instant.
- Check: The network log shows the prefetch before the click.
- Source: https://developer.chrome.com/docs/web-platform/prerender-pages (editor addition)
- Sleak: missing

## Part N. Content and microcopy

**N1. Lead with the action or status**
- Rule: Start every screen and message with the action, object or status, not "Welcome to".
- Why: Users scan the first words.
- Check: Grep for "Welcome to" and openers.
- Source: Sleak
- Sleak: covered (references/content-copy.md)

**N2. Title and primary button tell the purpose**
- Rule: Make the title plus the primary button alone explain the screen.
- Why: Most users read only those.
- Check: Hide everything else. The purpose is still clear.
- Source: Sleak
- Sleak: covered (references/content-copy.md)

**N3. One job per string, one instruction per line**
- Rule: Give each string one job, keep helper text to one line, and put each instruction on its own line or step.
- Why: Easier scanning and less memory load.
- Check: No paragraph holds more than one instruction.
- Source: Sleak; https://www.w3.org/TR/coga-usable/ (4.4.5, 4.4.9)
- Sleak: covered (references/content-copy.md)

**N4. Plain, literal, active**
- Rule: Use plain familiar words, active voice and positive wording; avoid idioms, metaphors, double negatives and nested clauses.
- Why: Figurative and complex syntax blocks users with cognitive or language disabilities and hurts translation.
- Check: Copy lint for passive voice, idioms and double negatives.
- Source: https://www.w3.org/TR/coga-usable/ (4.4.1-4.4.4); https://styleguide.mailchimp.com/voice-and-tone/ ; https://guidance.publishing.service.gov.uk/writing-to-gov-uk-standards/style-guides/a-to-z-style-guide/
- Sleak: partial (references/content-copy.md)

**N5. Sentences under 25 words**
- Rule: Split sentences over 25 words and explain technical terms and acronyms on first use.
- Why: Shorter plain text is read faster.
- Check: Word-count lint at 25. Each acronym is defined or on a known list.
- Source: https://guidance.publishing.service.gov.uk/writing-to-gov-uk-standards/style-guides/a-to-z-style-guide/
- Sleak: missing

**N6. Users' words, one term per concept**
- Rule: Use the users' vocabulary and keep one glossary term per concept across the product.
- Why: Users should not wonder whether two words mean the same thing.
- Check: A UI glossary exists. Search for synonyms of each concept.
- Source: https://www.nngroup.com/articles/ten-usability-heuristics/ (H2, H4); https://www.cs.umd.edu/users/ben/goldenrules.html (rule 1)
- Sleak: missing

**N7. Tone ladder**
- Rule: Set tone by the reader's state: neutral and helpful for errors and confusion, warm and short for success, serious and exact for money, security and destructive actions.
- Why: One tone cannot fit every moment.
- Check: Each message type has a documented tone level.
- Source: https://styleguide.mailchimp.com/voice-and-tone/
- Sleak: missing

**N8. Clear before clever**
- Rule: Be clear before funny; no jokes, "Oops" or exclamation marks in errors, alerts, billing or destructive copy.
- Why: Cheer on a failure reads as mockery.
- Check: Grep error strings for "!", "oops" and "whoops".
- Source: https://styleguide.mailchimp.com/voice-and-tone/ ; https://styleguide.mailchimp.com/grammar-and-mechanics/ ; Sleak
- Sleak: partial (references/content-copy.md)

**N9. Error message template**
- Rule: Say what went wrong and how to fix it; use an instruction for empty fields ("Enter your email"), a description for rule failures ("Name must be 35 characters or less"), and one message per failure type.
- Why: Generic messages give no action.
- Check: Each validation rule maps to its own message with a fix.
- Source: https://design-system.service.gov.uk/components/error-message/ ; https://www.w3.org/WAI/WCAG22/Understanding/error-suggestion.html ; Sleak
- Sleak: covered (references/content-copy.md)

**N10. No blame words**
- Rule: Avoid "invalid", "illegal", "forbidden", "you forgot", "please" and "sorry" in error copy.
- Why: Blame and filler slow and annoy users.
- Check: Lint error strings for the list.
- Source: https://design-system.service.gov.uk/components/error-message/ ; https://www.nngroup.com/articles/error-message-guidelines/
- Sleak: partial (references/content-copy.md)

**N11. Keep codes, hide raw codes alone**
- Rule: Keep exact error codes and field names, but never show a code without a plain explanation.
- Why: Codes help support; alone they help nobody.
- Check: No message is code-only.
- Source: https://www.nngroup.com/articles/error-message-guidelines/ ; Sleak
- Sleak: covered (references/content-copy.md)

**N12. Specific link text**
- Rule: Make link text specific and front-loaded, never "Click here" or "Read more", and say when a link opens a new tab.
- Why: Links are read out of context.
- Check: Grep link text for "click here", "read more", "here".
- Source: https://guidance.publishing.service.gov.uk/writing-to-gov-uk-standards/style-guides/a-to-z-style-guide/ ; Sleak
- Sleak: covered (references/content-copy.md, references/components.md)

**N13. Say "select", not "click"**
- Rule: Use "select" or "choose" in instructions.
- Why: Not everyone clicks.
- Check: Grep instruction copy for "click".
- Source: https://guidance.publishing.service.gov.uk/writing-to-gov-uk-standards/style-guides/a-to-z-style-guide/
- Sleak: missing

**N14. Sentence case and lists**
- Rule: Use sentence case for titles, labels and buttons; give bullets a lead-in line and keep each to one sentence.
- Why: Consistent, scannable structure.
- Check: Style lint headings and labels.
- Source: https://guidance.publishing.service.gov.uk/writing-to-gov-uk-standards/style-guides/a-to-z-style-guide/ ; Sleak
- Sleak: covered (references/content-copy.md)

**N15. Number style**
- Rule: Use numerals, a thousands separator above 999, a leading zero on decimals, and the % sign.
- Why: Numbers scan faster.
- Check: Number format lint.
- Source: https://guidance.publishing.service.gov.uk/writing-to-gov-uk-standards/style-guides/a-to-z-style-guide/ ; Sleak
- Sleak: partial (references/content-copy.md, numerals)

**N16. Unambiguous dates and times**
- Rule: In written copy, spell out the month ("2 June 2017" or "June 2, 2017") and use "to" for ranges. Formatter and time zone rules live in P11 and P17.
- Why: 03/04/02 means different dates in different countries.
- Check: No hand-built numeric dates. Scheduled events show a time zone.
- Source: https://www.w3.org/International/questions/qa-date-format ; https://styleguide.mailchimp.com/grammar-and-mechanics/
- Sleak: missing

**N17. Money style**
- Rule: Put the currency first, show decimals only when non-zero ($20, $19.99), and use million or billion for large amounts.
- Why: Consistent money reads faster.
- Check: Currency format lint.
- Source: https://styleguide.mailchimp.com/grammar-and-mechanics/
- Sleak: missing

**N18. Explain numbers in words**
- Rule: Give key metrics a plain-words explanation and give long content a summary.
- Why: Some users cannot interpret numbers or long text.
- Check: KPIs have a sentence that explains them.
- Source: https://www.w3.org/TR/coga-usable/ (4.4.8, 4.4.13)
- Sleak: missing

**N19. Specific beats vague**
- Rule: Use exact numbers, names and units, and drop any claim you cannot back with a number.
- Why: Vague claims erode trust.
- Check: Each claim has a figure or is removed.
- Source: Sleak
- Sleak: covered (references/content-copy.md)

**N20. Cut AI tells and filler**
- Rule: Remove openers, recaps, puffery, forced triads, chatbot tics and em-dash overuse, but never drop negations, units or legal text.
- Why: Filler hides the point and reads as generated.
- Check: Self-audit against the AI-tell list.
- Source: Sleak
- Sleak: covered (references/content-copy.md)

**N21. Parallel items, parallel form**
- Rule: Give parallel elements the same grammar and similar length, and cap visible lists at about five.
- Why: Parallel form scans faster.
- Check: Sibling cards and list items share structure.
- Source: Sleak
- Sleak: covered (references/content-copy.md)

**N22. Direct permission asks**
- Rule: Ask for permissions directly ("Allow notifications") with a Skip, not "Would you like to…?".
- Why: Direct asks are faster to decide.
- Check: Grep for "Would you like".
- Source: Sleak
- Sleak: covered (references/content-copy.md)

**N23. Proofread and link-check**
- Rule: Run spelling and broken-link checks in CI.
- Why: Typos and broken links quickly undermine credibility.
- Check: CI has a spellcheck and a link-check step.
- Source: https://www.nngroup.com/articles/trustworthy-design/
- Sleak: missing

## Part O. Accessibility

**O1. WCAG 2.2 AA is the floor**
- Rule: Meet WCAG 2.2 AA on every screen, and verify by keyboard, screen reader and the accessibility tree, not only by automated tools.
- Why: Automated tools find only part of the issues.
- Check: axe in CI plus a manual keyboard and screen reader pass per release.
- Source: https://www.w3.org/TR/WCAG22/ ; Sleak
- Sleak: covered (references/accessibility.md)

**O2. Every control has a name**
- Rule: Give every control an accessible name: aria-label on icon buttons, a real label on inputs, alt on meaningful images and alt="" on decorative ones.
- Why: A nameless control is invisible to screen reader and voice users (F111).
- Check: Accessibility tree dump: no button or link with an empty name.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/label-in-name.html ; Sleak
- Sleak: covered (references/accessibility.md)

**O3. Name contains the visible label**
- Rule: Make the accessible name include the visible label text, ideally at the start.
- Why: Voice users say the words they see (WCAG 2.5.3).
- Check: Script: visible text is a substring of the accessible name.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/label-in-name.html
- Sleak: missing

**O4. Native elements first**
- Rule: Use native button, a, input, dialog and details before ARIA, and when you add a role, implement its full keyboard behavior.
- Why: A role is a promise; wrong ARIA is worse than none.
- Check: Grep for role= on div and span. Each has the matching keys and states.
- Source: https://www.w3.org/WAI/ARIA/apg/practices/read-me-first/ ; Sleak
- Sleak: covered (references/accessibility.md)

**O5. Visible focus, never hidden**
- Rule: Meet WCAG 2.4.7 Focus Visible (AA) on every control, never remove the outline without a replacement, and adopt the 2.4.13 Focus Appearance metric (indicator area at least a 2 CSS px perimeter of the component, and at least 3:1 between the same pixels in focused and unfocused states) as a house target that is labeled AAA, not AA.
- Why: Keyboard users must see where they are (WCAG 2.4.7 is AA; 2.4.13 is AAA and measures focused against unfocused pixels of the same element).
- Check: Tab through every control and screenshot. Grep for outline: none without replacement. The focus script compares focused and unfocused pixels of the same element.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/focus-appearance.html ; https://carbondesignsystem.com/elements/color/overview/ ; Sleak
- Sleak: covered (references/accessibility.md, references/contrast.md)

**O6. Focus not covered by sticky UI**
- Rule: Keep the focused element at least partly visible under sticky headers, footers and banners, using scroll-padding.
- Why: Hidden focus looks like a frozen page (WCAG 2.4.11).
- Check: Tab a long page with sticky bars at 100% and 200% zoom.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/focus-not-obscured-minimum.html
- Sleak: missing

**O7. Focus order follows reading order**
- Rule: Match DOM order to visual order, never use positive tabindex, and insert dynamic content right after its trigger.
- Why: Random focus jumps break the mental model (WCAG 2.4.3).
- Check: Grep for tabindex greater than 0. Tab order matches reading order.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/focus-order.html ; Sleak
- Sleak: partial (references/accessibility.md)

**O8. One tab stop per composite widget**
- Rule: Put only one element of tabs, toolbars, listboxes, radio groups and grids in the tab sequence and move inside with arrow keys (roving tabindex or aria-activedescendant).
- Why: Otherwise users tab through every item.
- Check: Tab into the widget: one stop; arrows move inside; Tab leaves.
- Source: https://www.w3.org/WAI/ARIA/apg/practices/keyboard-interface/
- Sleak: missing

**O9. No keyboard traps, expected keys work**
- Rule: Make every control work by keyboard, let focus leave every widget, and support Esc, arrows, Enter and Space as expected.
- Why: One trap blocks the whole page (WCAG 2.1.2).
- Check: Tab the whole page without a mouse.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/no-keyboard-trap.html ; Sleak
- Sleak: covered (references/accessibility.md)

**O10. Never drop focus to body**
- Rule: When a dialog closes or a focused item is deleted, move focus to the trigger or the next logical item.
- Why: Focus on body strands keyboard and screen reader users.
- Check: Delete the focused row and close every dialog. document.activeElement is not body.
- Source: https://www.w3.org/WAI/ARIA/apg/practices/keyboard-interface/
- Sleak: missing

**O11. Single-key shortcuts can be controlled**
- Rule: Let users turn off or remap single-character shortcuts, or make them work only while the component has focus.
- Why: Voice and keyboard users trigger them by accident (WCAG 2.1.4).
- Check: List single-key shortcuts and their setting or scope.
- Source: https://www.w3.org/TR/WCAG22/
- Sleak: missing

**O12. Structure is real markup**
- Rule: Use one h1, no skipped heading levels, landmarks, list markup and table headers with scope, and write headings and links that make sense out of context.
- Why: Screen reader users navigate by structure.
- Check: Heading outline and landmark audit.
- Source: Sleak; https://www.w3.org/TR/WCAG22/
- Sleak: covered (references/accessibility.md)

**O13. Declare the language**
- Rule: Set lang on html and on passages in another language.
- Why: Screen readers pick pronunciation and browsers pick hyphenation from it (WCAG 3.1.1, 3.1.2).
- Check: html has a valid lang.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/language-of-page.html
- Sleak: missing

**O14. Reflow at 320 px**
- Rule: Make content work at 320 CSS px wide (400% zoom of 1280) with scrolling in one direction only, except maps, data tables and editing toolbars.
- Why: Low-vision users zoom instead of scrolling sideways (WCAG 1.4.10).
- Check: Viewport 320x256: no horizontal scroll on text pages.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/reflow.html
- Sleak: partial (references/accessibility.md, 200% zoom)

**O15. Survive user text spacing**
- Rule: Let containers grow when users set line height 1.5, paragraph spacing 2x, letter spacing 0.12em and word spacing 0.16em.
- Why: Users with dyslexia override spacing (WCAG 1.4.12).
- Check: Inject the four values. No clipped text.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/text-spacing.html
- Sleak: missing

**O16. Time limits can be extended**
- Rule: For any time limit, let users turn it off, adjust it to at least 10x, or warn them before it expires and give at least 20 seconds to extend it with a simple action, at least ten times. Restore state after a timeout.
- Why: Slower users need more time (WCAG 2.2.1, Level A).
- Check: Let a session run to the warning. The extend action stays available at least 20 s and works 10 times in a row.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/timing-adjustable.html
- Sleak: missing

**O17. Do not lock orientation**
- Rule: Support portrait and landscape unless one is essential.
- Why: Users with mounted devices cannot rotate (WCAG 1.3.4).
- Check: Rotate the emulator. Layout works both ways.
- Source: https://www.w3.org/TR/WCAG22/
- Sleak: missing

**O18. Design for magnifiers**
- Rule: Keep related actions and their feedback close together and left-align primary actions.
- Why: Magnifier users see a small part of the screen.
- Check: At 400% zoom the feedback for an action is in view of the action.
- Source: Sleak
- Sleak: covered (references/accessibility.md)

**O19. Visual cues have an accessible twin**
- Rule: Give every visual or motion cue a programmatic equivalent (aria-invalid, aria-expanded, aria-current, live regions).
- Why: Screen readers do not see styling.
- Check: For each visual state, the accessibility tree shows a matching property.
- Source: Sleak; https://www.w3.org/WAI/ARIA/apg/
- Sleak: covered (references/accessibility.md)

**O20. Automate what can be automated**
- Rule: Run axe-core (or similar) and the contrast script in CI and fail on new violations.
- Why: Regressions are cheap to catch early.
- Check: CI has an accessibility step.
- Source: https://github.com/dequelabs/axe-core (editor addition); Sleak
- Sleak: partial (references/contrast.md, contrast in CI)

**O21. Build accessibility into shared components**
- Rule: Put focus, names, roles and keyboard support into the shared component library, not into each screen.
- Why: One fix then reaches every use.
- Check: Component tests cover keyboard and name for each component.
- Source: Sleak
- Sleak: covered (references/design-systems.md)

**O22. Same function, same name everywhere**
- Rule: Give components with the same function the same label, icon and accessible name on every page (one "Search", not "Search" here and "Find" there).
- Why: WCAG 3.2.4 Consistent Identification (AA) requires it, and users learn controls by name and icon.
- Check: Collect the accessible names of controls per function across routes. Each function maps to one name and one icon.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/consistent-identification.html
- Sleak: missing

**O23. Captions on prerecorded video**
- Rule: Provide captions for all prerecorded audio in video (tutorials, clips, highlights), unless the video is a clearly labeled alternative for text.
- Why: Deaf and hard-of-hearing users and muted viewers miss the audio (WCAG 1.2.2, Level A).
- Check: Every video element has a captions track or burned-in captions.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/captions-prerecorded.html
- Sleak: missing

## Part P. Inclusion and internationalization

**P1. Name the exclusion**
- Rule: In every design review ask who cannot use this and why, and record the answer.
- Why: Exclusion comes from solving with our own biases.
- Check: Review notes have an exclusion line.
- Source: https://inclusive.microsoft.design/
- Sleak: missing

**P2. Solve for one, extend to many**
- Rule: Start from people with permanent disabilities and extend the solution to temporary and situational limits.
- Why: The result serves everyone.
- Check: For each feature, list a permanent, temporary and situational user.
- Source: https://inclusive.microsoft.design/ ; Sleak
- Sleak: partial (references/accessibility.md)

**P3. Test with diverse users**
- Rule: Include screen reader, keyboard-only, zoom, voice-control and non-native-speaker users in research throughout the process.
- Why: Automated checks do not replace users.
- Check: The test plan names these groups.
- Source: https://inclusive.microsoft.design/ ; https://www.cs.umd.edu/users/ben/goldenrules.html (rule 2)
- Sleak: missing

**P4. Novices and experts both**
- Rule: Give novices explanations and experts shortcuts, and test on a low-end device.
- Why: Interfaces fail narrow assumptions.
- Check: Each core task has a visible path and a shortcut.
- Source: https://www.cs.umd.edu/users/ben/goldenrules.html (rule 2); https://www.nngroup.com/articles/ten-usability-heuristics/ (H7)
- Sleak: missing

**P5. Expect text expansion**
- Rule: Design for translations 200-300% longer for strings up to 10 characters and 130-200% for longer ones; avoid fixed-width containers.
- Why: Short strings grow most.
- Check: Pseudo-localize with +40% and +300% for short labels. No clipping.
- Source: https://www.w3.org/International/articles/article-text-size
- Sleak: missing

**P6. Tall scripts and long words**
- Rule: Leave vertical room for Thai, Arabic, Chinese and Japanese, and allow long unbreakable words such as German compounds.
- Why: Taller glyphs and compounds break tight layouts.
- Check: Render sample strings in these scripts.
- Source: https://www.w3.org/International/articles/article-text-size
- Sleak: missing

**P7. Do not abbreviate to fit**
- Rule: Fix space problems with flexible layout, not abbreviations.
- Why: Some languages cannot abbreviate well.
- Check: Grep strings for ad hoc abbreviations.
- Source: https://www.w3.org/International/articles/article-text-size
- Sleak: missing

**P8. Logical properties**
- Rule: Use start and end logical properties (margin-inline-start, text-align: start) instead of left and right.
- Why: Layout then mirrors in RTL automatically.
- Check: Grep CSS for left and right properties. Flip dir=rtl and inspect.
- Source: https://www.w3.org/International/questions/qa-html-dir
- Sleak: missing

**P9. Direction in markup**
- Rule: Set dir on html for RTL pages, use dir=auto on user-supplied text and bdi for inserted names.
- Why: Mixed-direction user content renders wrong otherwise.
- Check: Test Arabic and Hebrew names in chat and form fields.
- Source: https://www.w3.org/International/questions/qa-html-dir
- Sleak: missing

**P10. Mirror only directional icons**
- Rule: In RTL mirror icons that show direction (back, forward, progress) and do not mirror others (play, clock, check, logos).
- Why: Wrong mirroring confuses meaning.
- Check: RTL screenshot review of the icon set.
- Source: https://m2.material.io/design/usability/bidirectionality.html (editor addition)
- Sleak: missing

**P11. Locale-aware formatting**
- Rule: Format dates, times, numbers and currency with Intl APIs for the user's locale, never with hand-built numeric dates (03/04/02 means different dates in different countries).
- Why: Separators and order differ by locale.
- Check: Grep for hand-built date and number strings. Test en-US, en-GB, de and ja.
- Source: https://www.w3.org/International/questions/qa-date-format
- Sleak: missing

**P12. CLDR plurals (includes the former G28, video O5)**
- Rule: Give zero, one and many their own words ("No results", "1 result", "5 results") through a plural API, never "result(s)". Use CLDR plural categories (zero, one, two, few, many, other) through ICU messages and keep the sentence structure the same across categories.
- Why: "1 results" looks careless, and Russian, Arabic and Welsh have up to six forms.
- Check: Render counts 0, 1, 2 and 5 and grep for "(s)". Test counts 0, 1, 2, 5 and 21 in Russian.
- Source: https://cldr.unicode.org/index/cldr-spec/plural-rules ; https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: missing

**P13. No concatenated sentences**
- Rule: Translate whole sentences with placeholders, never glue fragments together in code.
- Why: Word order differs between languages.
- Check: Grep for string concatenation around translated text.
- Source: https://unicode-org.github.io/icu/userguide/format_parse/messages/ (editor addition)
- Sleak: missing

**P14. Let users adapt the UI**
- Rule: Offer motion and density settings and a simplified mode where useful, and never block extensions, password managers or assistive tools.
- Why: Adaptation serves many cognitive needs (COGA objective 8).
- Check: Settings expose motion and density; browser extensions still work.
- Source: https://www.w3.org/TR/coga-usable/ (4.9.1-4.9.4)
- Sleak: missing

**P15. Relative time for recency, absolute on demand**
- Rule: Show recent times as relative ("5 minutes ago") and expose the absolute time on hover and to assistive tech through <time datetime> with a title. Use absolute times when users need the exact moment.
- Why: Relative time reads fastest; absolute time is needed to find and correlate events.
- Check: Every relative timestamp is a <time> element with datetime and a title holding the absolute value.
- Source: https://cloudscape.design/patterns/general/timestamps/
- Sleak: missing

**P16. Relative time steps**
- Rule: Use fixed relative steps: under 60 s "Now", then minutes, hours, days (to 31), weeks, months, years, and "In N unit" for the future, produced by Intl.RelativeTimeFormat with numeric: "auto".
- Why: One scale keeps timestamps consistent, and the Intl API localizes words like "yesterday".
- Check: Render offsets of 30 s, 5 min, 3 h, 2 d, 3 w, 5 mo and 2 y in two locales. Output follows the steps.
- Source: https://cloudscape.design/patterns/general/timestamps/ ; https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/Intl/RelativeTimeFormat
- Sleak: missing

**P17. Absolute times carry the time zone**
- Rule: Show every absolute time that people act on (schedules, logs, stream start) with its UTC offset or zone, including UTC itself, and default to the viewer's zone.
- Why: A time without a zone is ambiguous for anyone in another zone.
- Check: Grep rendered absolute times. Each has a zone or offset.
- Source: https://cloudscape.design/patterns/general/timestamps/
- Sleak: missing

**P18. Durations in the unit that matters**
- Rule: Show billed or limited durations in the unit they are billed or limited in ("32 hours", not "1 day, 8 hours").
- Why: Mixed units force mental conversion against the limit.
- Check: Usage and quota screens use the billing unit.
- Source: https://cloudscape.design/patterns/general/timestamps/
- Sleak: missing

## Part Q. Cognition and UX laws

**Q1. Use the ten heuristics as a review lens**
- Rule: Review every flow against Nielsen's ten heuristics: status, real-world match, control, consistency, error prevention, recognition, flexibility, minimalism, error recovery and help.
- Why: They catch most usability problems cheaply.
- Check: Each review lists findings per heuristic with severity.
- Source: https://www.nngroup.com/articles/ten-usability-heuristics/
- Sleak: missing

**Q2. Recognition over recall**
- Rule: Keep options, recent items and history visible, and never make users remember a value, command or gesture from another screen.
- Why: Recognition has more cues and is easier than recall.
- Check: No flow needs a value from a previous screen; gestures have a visible cue.
- Source: https://www.nngroup.com/articles/recognition-and-recall/ ; https://www.cs.umd.edu/users/ben/goldenrules.html (rule 8); https://www.w3.org/TR/coga-usable/ (4.7.5)
- Sleak: missing

**Q3. Chunk by meaning, not by seven**
- Rule: Group content into small meaningful chunks with headings, and never use "7 plus or minus 2" as a hard cap.
- Why: Capacity varies; chunking speeds scanning.
- Check: Groups are justified by meaning.
- Source: https://lawsofux.com/millers-law/ ; https://lawsofux.com/chunking/
- Sleak: partial (references/layout-spacing.md)

**Q4. Cut extraneous load**
- Rule: Remove decorative or redundant elements and controls that do not aid the task.
- Why: Extraneous load is wasted effort.
- Check: Each element answers "what task does this support?".
- Source: https://lawsofux.com/cognitive-load/ ; Sleak
- Sleak: partial (references/ux.md)

**Q5. Fewer choices when speed matters (Hick)**
- Rule: Cut options at decision points, split complex tasks into steps, and highlight a recommended option.
- Why: Decision time grows with the number of options.
- Check: Count options per decision point; large menus have grouping or search.
- Source: https://lawsofux.com/hicks-law/ ; Sleak
- Sleak: covered (references/ux.md)

**Q6. Compare side by side**
- Rule: Show comparable options (pricing tiers, plans) side by side with aligned attributes and one featured option.
- Why: It eases decisions and fights choice overload.
- Check: Comparable options share one view with aligned rows.
- Source: https://lawsofux.com/choice-overload/
- Sleak: missing

**Q7. Progressive disclosure, two levels**
- Rule: Show the frequent options first, put advanced ones behind one clearly labeled control chosen from usage data, and stop at two levels.
- Why: Three or more levels lose users.
- Check: No option is more than two disclosure steps deep. The split is backed by data.
- Source: https://www.nngroup.com/articles/progressive-disclosure/ ; Sleak
- Sleak: partial (references/ux.md)

**Q8. Big and near (Fitts)**
- Rule: Make frequent and primary targets larger and closer to where the pointer or thumb already is.
- Why: Reach time falls as targets get closer and bigger.
- Check: The primary action is larger than secondaries and sits near related content.
- Source: https://lawsofux.com/ ; Sleak
- Sleak: covered (references/ux.md)

**Q9. Follow conventions (Jakob)**
- Rule: Use familiar patterns; innovate only with evidence that the new pattern is clearly better, and explain it.
- Why: Users spend most time in other products.
- Check: Each novel pattern records the convention it replaces and the evidence.
- Source: https://lawsofux.com/jakobs-law/ ; https://www.w3.org/TR/coga-usable/ (4.2.2); Sleak
- Sleak: covered (references/ux.md)

**Q10. Bridge redesigns**
- Rule: When you change a familiar interface, offer a temporary way back to the old one or a guided change.
- Why: Gradual adaptation keeps users.
- Check: Major redesigns have an opt-out period or a what-changed guide.
- Source: https://lawsofux.com/jakobs-law/
- Sleak: missing

**Q11. Learn the mental model first**
- Rule: Find users' mental models with think-aloud tests and card sorts before designing, and fix mismatches by changing the system or the labels.
- Why: Users' models differ from the designer's.
- Check: Research notes list the expected model per key concept.
- Source: https://www.nngroup.com/articles/mental-models/
- Sleak: partial (references/principles.md)

**Q12. Do not break expectations**
- Rule: Do not preselect add-ons or put several search boxes on one page. Back behavior lives in I5.
- Why: These break mental models and feel deceptive.
- Check: One search per page; no preselected paid add-ons.
- Source: https://www.nngroup.com/articles/mental-models/
- Sleak: missing

**Q13. The system image teaches the model**
- Rule: Make the interface itself show how the main object works.
- Why: Users learn from the system, not from designers (Norman).
- Check: After 5 minutes a new user explains the main object in one sentence.
- Source: Norman, The Design of Everyday Things (2013), Conceptual Models and The System Image
- Sleak: missing

**Q14. Signifiers show what is possible**
- Rule: Make every possible action visible through a signifier (button shape, handle, label, cursor).
- Why: An action nobody perceives does not help.
- Check: A new user points to every clickable item unprompted.
- Source: Norman, The Design of Everyday Things (2013), ch. 1
- Sleak: partial (references/components.md)

**Q15. Natural mapping**
- Rule: Arrange controls in the same layout or order as the things they affect.
- Why: Mapping removes the need for labels and memory.
- Check: Control position matches effect position or sequence.
- Source: Norman, The Design of Everyday Things (2013), ch. 3
- Sleak: missing

**Q16. Constraints and forcing functions**
- Rule: Use physical, cultural, semantic and logical constraints to guide the right action, and forcing functions (lock-in, lock-out, interlock) for dangerous steps.
- Why: Constraints prevent wrong actions without instructions.
- Check: Each high-risk action names its constraint.
- Source: Norman, The Design of Everyday Things (2013), ch. 4
- Sleak: missing

**Q17. Slips need guards, mistakes need clarity**
- Rule: Fix slips (right goal, wrong action) with constraints, defaults and undo, and fix mistakes (wrong goal) with clearer models, labels and previews.
- Why: The two error types need different fixes.
- Check: Each recurring error is classified and has the matching fix.
- Source: https://www.nngroup.com/articles/slips/
- Sleak: missing

**Q18. The system absorbs complexity (Tesler)**
- Rule: Move unavoidable complexity into the system (defaults, inference, automation), not onto the user.
- Why: Complexity cannot be removed, only moved.
- Check: For each complex task, list what the system does for the user.
- Source: https://lawsofux.com/teslers-law/
- Sleak: missing

**Q19. Polish the vital few (Pareto)**
- Rule: Spend most design effort on the features most users use, chosen from usage data.
- Why: About 80% of use comes from 20% of features.
- Check: The top features by usage are polished before long-tail ones.
- Source: https://lawsofux.com/pareto-principle/
- Sleak: missing

**Q20. Show progress toward the goal**
- Rule: Show progress in multi-step tasks and consider a head start (first step pre-credited).
- Why: People speed up as they near a goal (goal-gradient).
- Check: Flows over two steps show progress.
- Source: https://lawsofux.com/goal-gradient-effect/ ; https://www.w3.org/TR/coga-usable/ (4.2.4)
- Sleak: partial (references/ux.md)

**Q21. Mark unfinished work**
- Rule: Mark incomplete tasks (draft badge, resume prompt) and offer one-click resume.
- Why: Unfinished tasks stay in mind and users return to them (Zeigarnik).
- Check: Interrupt a flow. The UI shows it as resumable.
- Source: https://lawsofux.com/zeigarnik-effect/
- Sleak: missing

**Q22. Signal that more exists**
- Rule: Show a peek, count or arrow when content continues beyond the visible area.
- Why: Users explore only what they can tell exists.
- Check: Every scroll or paged region shows a hint of more.
- Source: https://lawsofux.com/zeigarnik-effect/
- Sleak: missing

**Q23. Design the peak and the end**
- Rule: Name the best moment and the last step of each journey and craft both; fix the worst moments first.
- Why: People judge an experience by its peak and its end.
- Check: The journey map names the peak and end per flow.
- Source: https://lawsofux.com/peak-end-rule/
- Sleak: missing

**Q26. Prevent complexity early**
- Rule: Record the simpler alternative considered in every new feature proposal.
- Why: Avoiding complexity is cheaper than hiding it later.
- Check: Proposals have a "simpler alternative" section.
- Source: https://lawsofux.com/occams-razor/
- Sleak: missing

## Part R. Trust, ethics and dark patterns

**R1. Four trust factors**
- Rule: Deliver design quality, upfront disclosure, correct and current content, and links to outside proof (reviews, references).
- Why: These four drive credibility in NN/g research.
- Check: A checklist of the four with evidence per item.
- Source: https://www.nngroup.com/articles/trustworthy-design/
- Sleak: missing

**R2. Disclose costs and policies up front**
- Rule: Show contact details, base price, fees, shipping and return or cancel policy before the final step, and show value before asking for sign-up.
- Why: Hidden information destroys trust.
- Check: All cost parts are visible before the pay button.
- Source: https://www.nngroup.com/articles/trustworthy-design/ ; https://www.w3.org/TR/coga-usable/ (4.5.11)
- Sleak: missing

**R3. No sneaking or hidden subscriptions**
- Rule: Show the full price and any recurring charge before commitment, and never add items or enroll users silently.
- Why: Users then choose on false information.
- Check: Walk checkout: the total and recurrence are shown; the cart holds only chosen items.
- Source: https://www.deceptive.design/types
- Sleak: missing

**R4. Leaving is as easy as joining**
- Rule: Make cancel, delete account, unsubscribe and opt-out as easy as sign-up, in the same channel, with no unrelated forced step.
- Why: Obstruction traps users; GDPR requires withdrawal to be as easy as consent.
- Check: Count steps to cancel versus to sign up. Cancel is equal or fewer.
- Source: https://www.deceptive.design/types ; https://gdpr-info.eu/art-7-gdpr/
- Sleak: missing

**R5. No fake urgency, scarcity or social proof**
- Rule: Show only real stock, real deadlines and real reviews; never invent timers, counts or activity alerts.
- Why: Fabricated pressure manipulates decisions.
- Check: Each timer, count or testimonial traces to a real data source.
- Source: https://www.deceptive.design/types
- Sleak: missing

**R6. No confirmshaming or nagging**
- Rule: Write neutral decline options ("No thanks"), avoid trick wording, and keep dismissed prompts dismissed.
- Why: Guilt and repetition steer users against their interest.
- Check: Read every opt-out label aloud. Dismissed prompts do not return in the same period.
- Source: https://www.deceptive.design/types
- Sleak: missing

**R7. Equal weight for consent choices**
- Rule: Give accept and decline the same size and visual weight in consent and privacy choices, and label ads as ads.
- Why: Visual interference hides the user's real choice. This is the one place where the scarce-accent rule must not pick a winner.
- Check: Accept and decline have the same size and contrast.
- Source: https://www.deceptive.design/types
- Sleak: missing

**R8. Comparable prices, real money**
- Rule: Show prices in comparable units and show the real-money cost next to any virtual currency.
- Why: Obscured comparisons hide the real cost.
- Check: Unit prices match; virtual items show the money equivalent.
- Source: https://www.deceptive.design/types
- Sleak: missing

**R9. Honest defaults**
- Rule: Leave marketing, add-on and data-sharing options unchecked by default, and pre-fill only what the user is likely to want.
- Why: Preselection is a named deceptive pattern.
- Check: All opt-in checkboxes start unchecked.
- Source: https://www.deceptive.design/types ; https://www.nngroup.com/articles/mental-models/
- Sleak: missing

**R10. Stopping points, not addiction**
- Rule: Do not build loops that exploit compulsion; give users natural stopping points and usage controls.
- Why: Engagement bought with wellbeing erodes trust.
- Check: Each engagement loop has a stop point and an off switch.
- Source: https://www.deceptive.design/types
- Sleak: missing

**R11. Consent is separate and recorded**
- Rule: Present consent as its own clear control in plain language, separate from terms, and keep a record of it.
- Why: GDPR Article 7 requires distinguishable, demonstrable consent.
- Check: A consent log exists; the consent control is not inside the terms.
- Source: https://gdpr-info.eu/art-7-gdpr/
- Sleak: missing

**R12. No bundled consent**
- Rule: Do not make the service depend on consent to processing it does not need.
- Why: Bundled consent is not freely given (GDPR Art. 7(4)).
- Check: Each non-essential data use is optional and the service works without it.
- Source: https://gdpr-info.eu/art-7-gdpr/
- Sleak: missing

**R13. Private by default**
- Rule: Collect only data needed for each purpose, keep it only as long as needed, and default new profiles and content to non-public.
- Why: GDPR Article 25 privacy by design and by default.
- Check: The data inventory maps each field to a purpose and retention; new items default to private.
- Source: https://gdpr-info.eu/art-25-gdpr/
- Sleak: missing

**R14. Ask for permissions in context**
- Rule: Ask for camera, location or notification permission at the moment of need, explain the benefit first, and keep the feature usable if the user declines.
- Why: Out-of-context prompts get denied and cannot easily be asked again.
- Check: No permission prompt fires on first load.
- Source: https://developer.apple.com/design/human-interface-guidelines/privacy (editor addition); Sleak
- Sleak: partial (references/content-copy.md, direct permission asks)

**R15. Show who can see it**
- Rule: Show the visibility of shared content (private, team, public) next to the content and before the user shares.
- Why: Users must not expose data by accident.
- Check: Every shareable object shows its visibility state.
- Source: https://gdpr-info.eu/art-25-gdpr/ (editor addition)
- Sleak: missing

**R16. Gamification serves the user's goal**
- Rule: Use points, streaks and badges only to reflect progress on a goal the user chose, never to punish a break or to push engagement for its own sake, and let users hide them.
- Why: Game mechanics tied to the product's goals instead of the user's turn into compulsion loops.
- Check: Each game mechanic names the user goal it reflects and has an off switch.
- Source: https://www.nngroup.com/articles/theory-user-delight/ ; https://www.deceptive.design/types
- Sleak: missing

## Part S. Responsive, touch and platform

**S1. Adapt by size class, keep all features**
- Rule: Change layout by available width and height, not device type, and keep every feature reachable at every size.
- Why: Window sizes vary and devices blur.
- Check: Test the smallest and largest sizes first; every feature is reachable.
- Source: https://developer.apple.com/design/human-interface-guidelines/layout
- Sleak: missing

**S2. Breakpoints are tokens**
- Rule: Define a small set of breakpoints as tokens and test at each one and at the extremes (320 and 1920+).
- Why: Ad hoc breakpoints create untested in-between states.
- Check: Grep media queries for values not in the token set.
- Source: https://carbondesignsystem.com/elements/2x-grid/overview/
- Sleak: missing

**S3. Container queries for components**
- Rule: Use container queries for reusable components and media queries for the page shell.
- Why: A component should adapt to its slot, not the viewport.
- Check: Cards and widgets respond through @container.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/CSS_containment/Container_queries
- Sleak: missing

**S4. Content first on small screens**
- Rule: Lead with the essentials on mobile and weigh the cost of every extra element.
- Why: Each added element pushes something below the fold.
- Check: The primary task and key data show without scrolling at 360px.
- Source: https://www.nngroup.com/articles/mobile-ux/
- Sleak: missing

**S5. Safe areas and window edges**
- Rule: Pad fixed edge UI with env(safe-area-inset-*), and on desktop avoid critical controls at the very bottom of a window.
- Why: Notches and system UI cut content; desktop windows get dragged below the screen edge.
- Check: Test on a notched emulator. Footer buttons are never covered.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/env ; https://developer.apple.com/design/human-interface-guidelines/layout
- Sleak: missing

**S6. Hover is an enhancement**
- Rule: Gate hover styles behind @media (hover: hover) and never hide essential actions behind hover.
- Why: Touch devices cannot hover.
- Check: Emulate hover: none. Every action is reachable.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/@media/hover ; Sleak
- Sleak: partial (references/motion.md)

**S7. Mobile input hygiene**
- Rule: Keep mobile input text at 16px or more, never disable zoom, set touch-action: manipulation, and avoid autofocus on mobile.
- Why: It prevents auto-zoom, blocked zoom and jumping keyboards.
- Check: Test on iOS Safari. The viewport meta has no user-scalable=no.
- Source: https://vercel.com/design/guidelines ; Sleak
- Sleak: partial (references/ux.md)

**S8. Every gesture has a simple alternative**
- Rule: Give every drag, swipe, pinch or path gesture a single-tap or click alternative (WCAG 2.5.1, 2.5.7).
- Why: Many users cannot drag or use multi-touch; a keyboard alternative alone does not satisfy 2.5.7.
- Check: List gestures. Each has a button equivalent.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/dragging-movements.html ; https://www.w3.org/TR/WCAG22/
- Sleak: missing

**S9. Drag and drop is visible and accessible**
- Rule: Show a grab handle and cursor, a lifted ghost, highlighted drop zones, neighbors that move aside in about 100 ms, a keyboard mode (Space to grab, arrows to move) with announcements, and a menu alternative such as "Move to…".
- Why: Invisible or silent dragging fails.
- Check: Reorder a list by mouse, by keyboard only, and by menu.
- Source: https://www.nngroup.com/articles/drag-drop/
- Sleak: missing

**S10. Motion input has a button**
- Rule: Give shake or tilt actions an on-screen control and a setting to turn motion off.
- Why: Users with mounted devices or tremors cannot or trigger it by accident (WCAG 2.5.4).
- Check: List device-motion handlers. Each has a control and an off switch.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/motion-actuation.html
- Sleak: missing

**S11. Design for interruption**
- Rule: Autosave progress on mobile and make resuming easy.
- Why: Mobile sessions are short and interrupted.
- Check: Kill and reopen the app mid-task. State is restored.
- Source: https://www.nngroup.com/articles/mobile-ux/
- Sleak: missing

**S12. Use the device instead of typing**
- Rule: Offer camera, location, biometrics and OS pickers where they fit.
- Why: Typing on mobile is slow and error-prone.
- Check: Forms offer the sensor option where one applies.
- Source: https://www.nngroup.com/articles/mobile-ux/
- Sleak: missing

**S13. Forgiving touch with undo**
- Rule: Make touch targets forgiving and make state-changing taps undoable.
- Why: Accidental taps are common.
- Check: Destructive or state-changing taps have undo.
- Source: https://www.nngroup.com/articles/mobile-ux/
- Sleak: missing

**S14. Respect platform conventions**
- Rule: On native platforms follow the platform guidelines (HIG, Material) for navigation, controls and gestures.
- Why: Users bring platform habits.
- Check: Each custom control documents the platform control it replaces.
- Source: https://developer.apple.com/design/human-interface-guidelines/ ; Sleak
- Sleak: partial (SKILL.md)

**S15. Printable pages print cleanly**
- Rule: Give receipts, invoices, reports and confirmation pages print styles that hide navigation and interactive chrome and keep the content readable on paper.
- Why: Users keep records by printing or saving as PDF; printed nav and dark backgrounds waste ink and hide content.
- Check: Print-preview each record page. No nav, no dark fills, content not cut.
- Source: https://developer.mozilla.org/en-US/docs/Web/CSS/CSS_media_queries/Printing ; https://design-system.service.gov.uk/patterns/confirmation-pages/
- Sleak: missing

## Part T. Data visualization

**T1. Dashboards read at a glance**
- Rule: Put critical information on one screen that reads at a glance with little interaction.
- Why: A dashboard has one job: communicate the critical state.
- Check: Five-second test: viewers name the key status.
- Source: https://www.nngroup.com/articles/dashboards-preattentive/
- Sleak: missing

**T2. About five main elements**
- Rule: Keep about five main elements per dashboard view, with the primary KPI largest and top-left, related metrics grouped, and defaults per role.
- Why: Overcrowding hides what matters.
- Check: Count top-level widgets per default view.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**T3. Position and length for quantities**
- Rule: Use bars, lines and dots for quantities and sort bars by value.
- Why: People judge position and length most accurately.
- Check: Comparison charts use bars or lines; bars are sorted.
- Source: https://www.nngroup.com/articles/dashboards-preattentive/
- Sleak: missing

**T4. Avoid area and angle**
- Rule: Avoid pies, donuts, gauges, treemaps and radar charts for precise comparison; use a pie only when one slice dominates and a bullet chart instead of a gauge.
- Why: Area and angle are hard to read.
- Check: No gauges or multi-slice pies in comparison views.
- Source: https://www.nngroup.com/articles/dashboards-preattentive/
- Sleak: missing

**T5. No 3D charts**
- Rule: Never use 3D or bevel effects on charts.
- Why: Perspective distorts values.
- Check: Chart config has no 3D.
- Source: https://www.nngroup.com/articles/dashboards-preattentive/
- Sleak: missing

**T6. Bars start at zero**
- Rule: Start bar and area axes at zero; if a line chart's axis does not start at zero, mark it.
- Why: Truncated bars exaggerate differences.
- Check: Bar chart y-axis minimum is 0.
- Source: Stephen Few, Show Me the Numbers (2012) (editor addition)
- Sleak: missing

**T7. Color is not magnitude**
- Rule: Use categorical color only as a secondary cue with shape or labels, and use sequential or diverging palettes for ordered data.
- Why: Hues are not perceived as ordered.
- Check: Charts pass grayscale and color-blind simulation.
- Source: https://www.nngroup.com/articles/dashboards-preattentive/ ; https://colorbrewer2.org (editor addition)
- Sleak: missing

**T8. Label directly**
- Rule: Label series next to the data instead of in a legend, keep text horizontal, and use tooltips only for dense charts.
- Why: Legends force a lookup.
- Check: Charts with up to about 5 series have direct labels.
- Source: https://data.europa.eu/apps/data-visualisation-guide/direct-labelling
- Sleak: missing

**T9. Chart marks are perceivable**
- Rule: Give informative chart marks 3:1 against their neighbors, and add patterns, markers or values where series differ only by hue.
- Why: Color-only series fail (WCAG 1.4.1, 1.4.11, F13).
- Check: Grayscale the chart. Each series is identifiable.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html ; https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html ; Sleak
- Sleak: partial (references/contrast.md)

**T10. Sparklines for trend**
- Rule: Put a sparkline beside key metrics, with no axes or legend, a short window (7 or 30 days) and the latest point marked.
- Why: Direction shows at a glance.
- Check: KPIs carry a sparkline.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**T11. Deltas have a sign and an arrow**
- Rule: Show change with an arrow, a sign and a percentage, not with color alone.
- Why: Color-only direction fails color-blind users.
- Check: Every delta has an arrow or sign.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

**T12. Charts have a text alternative**
- Rule: Give each chart a short summary of its point and access to the underlying data table.
- Why: Screen reader users cannot read the picture.
- Check: Each chart has a caption and a data table link or toggle.
- Source: https://www.w3.org/WAI/tutorials/images/complex/ (editor addition)
- Sleak: missing

**T13. Cadence fits the dashboard type**
- Rule: Update operational dashboards continuously and analytical dashboards on a slower schedule, and declare which one it is.
- Why: Update cost should match decision speed.
- Check: Each dashboard declares its type and refresh rate.
- Source: https://www.nngroup.com/articles/dashboards-preattentive/
- Sleak: missing

**T14. Abbreviate numbers only for space**
- Rule: In charts, follow G25: abbreviate (1k) only on axis labels and tiles, and show the full number in the tooltip and in any data table.
- Why: Full numbers are unambiguous.
- Check: Abbreviations appear only in constrained slots, and each has its exact value in a tooltip.
- Source: https://styleguide.mailchimp.com/grammar-and-mechanics/
- Sleak: missing

## Part U. Onboarding, help, settings and power users

**U1. No launch tutorials**
- Rule: Do not force a tour at launch; use a walkthrough only for really novel interactions, and make it hands-on.
- Why: Users want to start, and they forget tutorials fast.
- Check: No forced tour on first load. No tour over 3 screens.
- Source: https://www.nngroup.com/articles/onboarding-tutorials/ ; https://www.nngroup.com/articles/recognition-and-recall/
- Sleak: missing

**U2. Contextual, dismissible, findable help**
- Rule: Show tips at the point of need, make them easy to dismiss and easy to find again (Help menu, What's new), and do not explain standard icons.
- Why: Help works best when it is needed.
- Check: Each help prompt has a dismiss and a persistent way back.
- Source: https://www.nngroup.com/articles/onboarding-tutorials/
- Sleak: missing

**U3. Help docs are task-based**
- Rule: Make help searchable, reachable in two actions or fewer, focused on tasks, with numbered steps.
- Why: When help is needed, it must be quick to use.
- Check: Help pages use numbered steps.
- Source: https://www.nngroup.com/articles/ten-usability-heuristics/ (H10)
- Sleak: missing

**U4. Onboarding is the first empty state**
- Rule: Teach through the first-use empty states and a short checklist with a head start, not through a separate tutorial.
- Why: Doing beats watching, and progress pulls users forward.
- Check: The first-run view has a checklist with the first item done.
- Source: https://www.nngroup.com/articles/empty-state-interface-design/ ; https://lawsofux.com/goal-gradient-effect/
- Sleak: missing

**U5. Settings are grouped by task and searchable**
- Rule: Group settings by user task, not by system module, put the most-changed ones first, and add search when there are more than about 20.
- Why: Users look for settings by goal.
- Check: Settings groups use task names.
- Source: https://developer.apple.com/design/human-interface-guidelines/settings (editor addition); https://www.nngroup.com/articles/progressive-disclosure/
- Sleak: missing

**U6. Settings show their effect and can reset**
- Rule: Preview the effect of a setting where possible, say whether it applies at once or on Save, and offer reset to default.
- Why: Users need to know what changed and how to undo it.
- Check: Each settings page has a clear save model and a reset.
- Source: https://www.nngroup.com/articles/toggle-switch-guidelines/ (editor addition)
- Sleak: missing

**U7. Shortcuts for frequent tasks**
- Rule: Add keyboard shortcuts for frequent tasks, never override standard ones, show them in menus and tooltips, offer a cheat sheet (often "?"), and support Mac and Windows modifiers.
- Why: Accelerators serve experts without confusing novices.
- Check: The shortcut list exists and is conflict-checked.
- Source: https://www.nngroup.com/articles/ten-usability-heuristics/ (H7); https://www.nngroup.com/articles/ui-copy/ ; Sleak
- Sleak: partial (references/ux.md)

**U8. Command palette for power users**
- Rule: In feature-rich apps offer a command palette (Ctrl/Cmd+K) that fuzzy-searches all commands and pages and shows each command's shortcut.
- Why: Experts reach any action without hunting in menus.
- Check: Every menu action is findable in the palette.
- Source: https://code.visualstudio.com/api/ux-guidelines/command-palette (editor addition)
- Sleak: missing

**U9. Let users tailor the frequent**
- Rule: Let users customize frequent actions, visible metrics and update pace.
- Why: Flexibility serves novice and expert.
- Check: Customization exists for the top frequent actions.
- Source: https://www.nngroup.com/articles/ten-usability-heuristics/ (H7)
- Sleak: missing

**U10. Defaults per role**
- Rule: Give each role a default view that shows what that role needs first.
- Why: One default cannot fit every role.
- Check: Each role's first screen is defined.
- Source: https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
- Sleak: missing

## Part V. Process and review

**V1. Context, audit, fix, verify**
- Rule: Work in the order context, audit, fix, verify, and never skip the audit.
- Why: Fixes without an audit miss the real problem.
- Check: Each report has the four sections.
- Source: Sleak
- Sleak: covered (SKILL.md)

**V2. Verify on the rendered result**
- Rule: Verify on screenshots and painted pixels of the running app, not on source.
- Why: The cascade changes what users see.
- Check: Each finding has a screenshot.
- Source: Sleak
- Sleak: covered (SKILL.md)

**V3. Smallest change that fixes the decision**
- Rule: Match the existing system and make the smallest change that fixes the decision.
- Why: One strong decision beats many tweaks.
- Check: The diff touches only the decision named in the finding.
- Source: Sleak
- Sleak: covered (SKILL.md)

**V4. Severity on every finding**
- Rule: Rate each finding High, Medium or Low, by its effect on hierarchy, geometry and usability.
- Why: Severity orders the work.
- Check: Each finding has a severity.
- Source: Sleak; https://www.nngroup.com/articles/how-to-conduct-a-heuristic-evaluation/
- Sleak: covered (SKILL.md)

**V5. Critique rubric**
- Rule: Critique against stated goals with a fixed rubric (Sleak core rules, the ten heuristics, the five states, accessibility), with 3-5 independent reviewers for big changes.
- Why: Taste-based critique is not repeatable; one reviewer finds about a third of problems.
- Check: A rubric score sheet exists per review.
- Source: https://www.nngroup.com/articles/how-to-conduct-a-heuristic-evaluation/ (editor addition); Sleak
- Sleak: partial (references/principles.md)

**V6. Evidence over assumption**
- Rule: Do generative research before design and evaluative research after, and replace one assumption with a fact per round.
- Why: Decisions from evidence hold up.
- Check: Each design round lists the assumption it tested.
- Source: Sleak
- Sleak: covered (references/principles.md)

**V7. Measure UX**
- Rule: Track task success, time on task, error rate and a satisfaction score (SEQ or SUS) for core flows, before and after changes. Keep tasks at or under the time users expect, using autofill and defaults (the measurable part of the former Q25).
- Why: Without numbers you cannot tell if a change helped.
- Check: Each core flow has baseline metrics.
- Source: https://www.nngroup.com/articles/usability-metrics/ (editor addition)
- Sleak: missing

**V8. Repeated errors are design bugs**
- Rule: Track error events, and treat an error that repeats 3 or more times in one attempt as a design defect.
- Why: Errors reveal design flaws.
- Check: Review the top five error events each release.
- Source: https://www.nngroup.com/articles/errors-forms-design-guidelines/
- Sleak: missing

**V9. Friction log**
- Rule: Walk each core flow and log every stop, doubt and extra step. Remove avoidable friction from core flows and match difficulty to user skill (the measurable part of the former Q24 flow law).
- Why: Small frictions add up and get missed in single-screen reviews.
- Check: A friction log exists per core flow and has no avoidable stop.
- Source: https://lawsofux.com/flow/
- Sleak: missing

**V10. Test with real users, early**
- Rule: Prototype at the lowest fidelity that answers the question and test with real users early and often.
- Why: Late testing makes fixes expensive.
- Check: Each feature has a test note before build.
- Source: Sleak
- Sleak: covered (references/principles.md)

**V11. Reuse before new**
- Rule: Search existing components and patterns before building a new one, and keep new ones consistent with the set.
- Why: Reuse reduces drift.
- Check: New component proposals cite the existing ones searched.
- Source: https://atlassian.design/foundations/iconography ; Sleak
- Sleak: covered (references/design-systems.md)

**V12. Lint the system**
- Rule: Lint for raw colors, spacing, radii, shadows, z-index and durations outside tokens, and fail CI on new ones.
- Why: Drift is cheapest to stop at commit time.
- Check: A token lint runs in CI.
- Source: https://carbondesignsystem.com/elements/color/overview/ ; Sleak
- Sleak: partial (references/design-systems.md)

**V13. Grill the brief**
- Rule: Before design, ask the open questions in numbered rounds with recommended answers, and stop when none are left.
- Why: Hidden assumptions cause rework.
- Check: The brief has a resolved question list.
- Source: Sleak
- Sleak: covered (references/principles.md)

**V14. Test the realistic worst case**
- Rule: Review every screen with real, long, missing and extreme data, every theme, 200% text and 320px width.
- Why: The happy path hides most defects.
- Check: The review checklist includes these renders.
- Source: https://vercel.com/design/guidelines ; https://www.youtube.com/watch?v=3OxMNHG4usM
- Sleak: missing

**V15. One token source, standard format**
- Rule: Store tokens once in the Design Tokens Community Group format ($value, $type, {alias} references) and generate both design-tool variables and code from that file.
- Why: Two hand-kept copies of the token set drift; the DTCG format is the stable exchange format between tools.
- Check: The repo has one tokens file in DTCG format. CSS variables and design-tool variables are generated from it in CI.
- Source: https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/
- Sleak: missing

**V16. Five users per round, several rounds**
- Rule: Run small qualitative usability tests with about five users per round and spend the budget on several rounds, retesting after each redesign.
- Why: Five users find about 85% of problems in Nielsen's model, and fixes need their own test.
- Check: The research plan shows rounds of about 5 with a retest after changes.
- Source: https://www.nngroup.com/articles/why-you-only-need-to-test-with-5-users/
- Sleak: missing

**V17. Track UX debt like tech debt**
- Rule: Log UX debt items in the product backlog with severity, frequency and journey stage, and reserve a fixed share of each cycle to pay them down.
- Why: UX debt grows and gets more expensive the longer it waits.
- Check: The backlog has a UX-debt label with severity fields; each cycle closes some items.
- Source: https://www.nngroup.com/articles/ux-debt/
- Sleak: missing

**V18. Find UX debt on a schedule**
- Rule: Review UI, copy, IA, accessibility and journey consistency for debt at a fixed interval, using test findings, support reports and analytics, and record intentional A/B variations so they are not counted as debt.
- Why: Debt is invisible until someone looks for it on purpose.
- Check: A recurring debt review exists with its inputs listed.
- Source: https://www.nngroup.com/articles/ux-debt/
- Sleak: missing

## Part W. Live streaming and overlays

**W1. Overlays stay inside the graphics-safe area**
- Rule: Keep overlay text and key graphics inside a 5% margin on each edge of the frame (graphics-safe), and nothing essential inside 3.5% (action-safe).
- Why: Players, platforms and capture scaling crop edges, and edge text is the first to vanish.
- Check: Overlay a 5% safe-area guide on a scene screenshot. No text crosses it.
- Source: https://tech.ebu.ch/publications/r095
- Sleak: missing

**W2. Overlays read at a glance, at distance and at low resolution**
- Rule: Design overlays for a viewer who glances from across a room or on a phone: few words, large type, high-contrast backing plate, and test at a downscaled resolution.
- Why: Viewers see the stream small, compressed and briefly; detail that works on the designer's monitor disappears.
- Check: Downscale a scene screenshot to 480p and view it at arm's length. Every overlay message reads in one glance.
- Source: https://developer.apple.com/design/human-interface-guidelines/designing-for-tvos (8 ft viewing distance) ; https://tech.ebu.ch/publications/r095
- Sleak: missing

**W3. Overlay text survives any background**
- Rule: Put overlay text on an opaque or near-opaque plate or a strong outline, because the game or camera behind it changes every frame.
- Why: Contrast measured on one frame fails on the next.
- Check: Place the overlay over the brightest and darkest scenes. Text passes 4.5:1 on both.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
- Sleak: partial (references/contrast.md: test against the resolved background and add a scrim)

**W4. Alerts never flash**
- Rule: Keep stream alerts and celebratory effects at 3 flashes per second or fewer and avoid large saturated red flashes.
- Why: Stream audiences are large and include people with photosensitive epilepsy (WCAG 2.3.1, Level A).
- Check: Run each alert animation through a flash analyzer.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html
- Sleak: missing

**W5. Alert audio is controlled**
- Rule: Give alert sounds and TTS a per-type volume and mute in the dashboard, and never play overlay audio without a streamer-set cap.
- Why: Uncontrolled alert audio drowns the streamer and the stream.
- Check: Each audio-producing alert type has a volume control and a mute.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/audio-control.html
- Sleak: missing

## Part X. AI features

**X1. Say what the AI can do and how well**
- Rule: State what an AI feature can do and how reliable it is at the point of use, and show uncertainty where it matters instead of a confident tone.
- Why: Users over-trust or under-trust AI unless expectations are set (Amershi et al., guidelines 1 and 2).
- Check: Each AI feature has a capability line and, where outputs vary, a confidence or verification cue.
- Source: https://www.microsoft.com/en-us/research/publication/guidelines-for-human-ai-interaction/
- Sleak: missing

**X2. Easy to invoke, dismiss and correct**
- Rule: Make AI suggestions one action to accept, one to dismiss and easy to edit before they apply, and make applied AI changes undoable.
- Why: AI is often wrong; correction and dismissal must cost less than doing the task by hand (guidelines 7, 8, 9).
- Check: For each AI action, count the steps to dismiss and to undo. Each is one step.
- Source: https://www.microsoft.com/en-us/research/publication/guidelines-for-human-ai-interaction/
- Sleak: missing

**X3. Scope down when unsure**
- Rule: When the model is uncertain, offer options or ask instead of acting, and never take outward actions (send, post, delete) on its own guess.
- Why: Acting on a low-confidence guess turns a wrong answer into damage (guideline 10).
- Check: Low-confidence paths show choices, not an executed action.
- Source: https://www.microsoft.com/en-us/research/publication/guidelines-for-human-ai-interaction/
- Sleak: missing

**X4. Explain and attribute AI output**
- Rule: Mark AI-generated content as AI-generated, and give a short reason or source for what the AI did.
- Why: Users need to know why it did that to judge whether to trust it (guideline 11).
- Check: Every AI output carries a label and a "why" or source link.
- Source: https://www.microsoft.com/en-us/research/publication/guidelines-for-human-ai-interaction/
- Sleak: missing

**X5. Global controls and change notices**
- Rule: Give users global settings to limit or turn off AI behavior, collect specific feedback on outputs, and tell users when AI behavior changes.
- Why: Users need control over a system that learns and changes (guidelines 15, 17, 18).
- Check: Settings has an AI section with an off switch. Release notes flag AI behavior changes in the product.
- Source: https://www.microsoft.com/en-us/research/publication/guidelines-for-human-ai-interaction/
- Sleak: missing

## Part Y. Sound and haptics

This part was labeled "E" in the critic's list. The id E is already taken by Shape, depth, icons and imagery, so it is Part Y here.

**Y1. No autoplay audio without control**
- Rule: Never autoplay audio longer than 3 seconds unless a visible control pauses or stops it, or sets its volume to zero independently of the system volume.
- Why: Autoplay audio drowns screen readers and startles users (WCAG 1.4.2, Level A).
- Check: Load each page with sound on. Any audio over 3 s has a pause or volume control at the top of the page.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/audio-control.html
- Sleak: missing

**Y2. Sound is optional and never the only signal**
- Rule: Pair every sound cue with a visual cue, give sounds their own mute and volume setting, and keep each sound tied to one cause.
- Why: Many users work muted or cannot hear; a sound that carries the only signal is lost.
- Check: Mute the app. Every event that plays a sound still shows a visible change.
- Source: https://www.w3.org/WAI/WCAG22/Understanding/audio-control.html ; https://developer.apple.com/design/human-interface-guidelines/playing-haptics
- Sleak: missing

**Y3. Haptics: consistent cause and effect**
- Rule: Use the same haptic pattern for the same kind of event everywhere, and match its intensity and sharpness to the animation it accompanies.
- Why: A haptic that does not reinforce one cause and effect is confusing and seems gratuitous (Apple HIG).
- Check: List haptic calls by event type. One pattern per event type.
- Source: https://developer.apple.com/design/human-interface-guidelines/playing-haptics
- Sleak: missing

**Y4. Haptics: sparing and optional**
- Rule: Do not play haptics on frequent events (scroll ticks, keystrokes), let users turn haptics off, and keep every flow fully usable without them.
- Why: Frequent haptics become tiresome, and some devices and users have none.
- Check: A haptics setting exists. No haptic fires on per-item scroll or per-keystroke events.
- Source: https://developer.apple.com/design/human-interface-guidelines/playing-haptics
- Sleak: missing

## Sources

Every source URL used in this list, one per line, sorted. The SAP workspaces page returned 403 to the fetch and is unverified. Verify it before it goes into Sleak.

https://atlassian.design/components/inline-edit/usage
https://atlassian.design/foundations/color
https://atlassian.design/foundations/content/designing-messages
https://atlassian.design/foundations/elevation
https://atlassian.design/foundations/iconography
https://atlassian.design/foundations/spacing
https://atlassian.design/foundations/typography
https://baymard.com/blog/autocomplete-design
https://baymard.com/blog/checkout-flow-average-form-fields
https://baymard.com/blog/inline-form-validation
https://carbondesignsystem.com/components/data-table/usage/
https://carbondesignsystem.com/elements/2x-grid/overview/
https://carbondesignsystem.com/elements/color/overview/
https://carbondesignsystem.com/elements/icons/usage/
https://carbondesignsystem.com/elements/spacing/overview/
https://carbondesignsystem.com/elements/typography/overview/
https://ckeditor.com/docs/ckeditor5/latest/features/collaboration/real-time-collaboration/users-in-real-time-collaboration.html
https://cldr.unicode.org/index/cldr-spec/plural-rules
https://cloudscape.design/patterns/general/timestamps/
https://code.visualstudio.com/api/ux-guidelines/command-palette
https://colorbrewer2.org
https://data.europa.eu/apps/data-visualisation-guide/direct-labelling
https://design-system.service.gov.uk/components/button/
https://design-system.service.gov.uk/components/date-input/
https://design-system.service.gov.uk/components/error-message/
https://design-system.service.gov.uk/components/file-upload/
https://design-system.service.gov.uk/components/notification-banner/
https://design-system.service.gov.uk/components/pagination/
https://design-system.service.gov.uk/components/password-input/
https://design-system.service.gov.uk/components/text-input/
https://design-system.service.gov.uk/patterns/check-answers/
https://design-system.service.gov.uk/patterns/complete-multiple-tasks/
https://design-system.service.gov.uk/patterns/confirmation-pages/
https://design-system.service.gov.uk/patterns/dates/
https://design-system.service.gov.uk/patterns/question-pages/
https://design-system.service.gov.uk/patterns/validation/
https://dev.wix.com/docs/wix-design-system/guidelines/interaction-behavior/notifications-and-states.md
https://developer.apple.com/design/human-interface-guidelines/
https://developer.apple.com/design/human-interface-guidelines/accessibility
https://developer.apple.com/design/human-interface-guidelines/color
https://developer.apple.com/design/human-interface-guidelines/dark-mode
https://developer.apple.com/design/human-interface-guidelines/designing-for-tvos
https://developer.apple.com/design/human-interface-guidelines/icons
https://developer.apple.com/design/human-interface-guidelines/images
https://developer.apple.com/design/human-interface-guidelines/layout
https://developer.apple.com/design/human-interface-guidelines/managing-notifications
https://developer.apple.com/design/human-interface-guidelines/materials
https://developer.apple.com/design/human-interface-guidelines/playing-haptics
https://developer.apple.com/design/human-interface-guidelines/privacy
https://developer.apple.com/design/human-interface-guidelines/settings
https://developer.apple.com/design/human-interface-guidelines/typography
https://developer.chrome.com/docs/devtools/rendering/emulate-css
https://developer.chrome.com/docs/web-platform/prerender-pages
https://developer.mozilla.org/en-US/docs/Web/API/Window/requestAnimationFrame
https://developer.mozilla.org/en-US/docs/Web/CSS/@media/forced-colors
https://developer.mozilla.org/en-US/docs/Web/CSS/@media/hover
https://developer.mozilla.org/en-US/docs/Web/CSS/@media/prefers-reduced-motion
https://developer.mozilla.org/en-US/docs/Web/CSS/CSS_containment/Container_queries
https://developer.mozilla.org/en-US/docs/Web/CSS/CSS_media_queries/Printing
https://developer.mozilla.org/en-US/docs/Web/CSS/color-scheme
https://developer.mozilla.org/en-US/docs/Web/CSS/env
https://developer.mozilla.org/en-US/docs/Web/CSS/font-variant-numeric
https://developer.mozilla.org/en-US/docs/Web/CSS/text-wrap
https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/dialog
https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/Intl/RelativeTimeFormat
https://directus.io/docs/guides/content/collaborative-editing/usage
https://gdpr-info.eu/art-25-gdpr/
https://gdpr-info.eu/art-7-gdpr/
https://github.com/dequelabs/axe-core
https://guidance.publishing.service.gov.uk/writing-to-gov-uk-standards/style-guides/a-to-z-style-guide/
https://inclusive.microsoft.design/
https://lawsofux.com/
https://lawsofux.com/aesthetic-usability-effect/
https://lawsofux.com/choice-overload/
https://lawsofux.com/chunking/
https://lawsofux.com/cognitive-load/
https://lawsofux.com/doherty-threshold/
https://lawsofux.com/flow/
https://lawsofux.com/goal-gradient-effect/
https://lawsofux.com/hicks-law/
https://lawsofux.com/jakobs-law/
https://lawsofux.com/law-of-common-region/
https://lawsofux.com/law-of-proximity/
https://lawsofux.com/law-of-similarity/
https://lawsofux.com/law-of-uniform-connectedness/
https://lawsofux.com/millers-law/
https://lawsofux.com/occams-razor/
https://lawsofux.com/pareto-principle/
https://lawsofux.com/peak-end-rule/
https://lawsofux.com/postels-law/
https://lawsofux.com/selective-attention/
https://lawsofux.com/serial-position-effect/
https://lawsofux.com/teslers-law/
https://lawsofux.com/von-restorff-effect/
https://lawsofux.com/zeigarnik-effect/
https://learn.microsoft.com/en-us/windows/apps/design/motion/timing-and-easing
https://m1.material.io/motion/duration-easing.html
https://m2.material.io/design/usability/bidirectionality.html
https://nngroup.com/articles/indicators-validations-notifications
https://practicaltypography.com/all-caps.html
https://practicaltypography.com/bold-or-italic.html
https://practicaltypography.com/centered-text.html
https://practicaltypography.com/color.html
https://practicaltypography.com/headings.html
https://practicaltypography.com/hyphenation.html
https://practicaltypography.com/justified-text.html
https://practicaltypography.com/letterspacing.html
https://practicaltypography.com/line-length.html
https://practicaltypography.com/line-spacing.html
https://practicaltypography.com/point-size.html
https://practicaltypography.com/underlining.html
https://primer.style/product/scenario-patterns/copy
https://raw.githubusercontent.com/material-components/material-components-android/master/docs/theming/Dark.md
https://raw.githubusercontent.com/material-components/material-components-android/master/docs/theming/Motion.md
https://refactoringui.com/
https://refactoringui.com/previews/building-your-color-palette/
https://refactoringui.com/previews/labels-are-a-last-resort/
https://refactoringui.com/previews/line-height-is-proportional
https://shopify.dev/docs/api/app-home/patterns/compositions/empty-state.md
https://smashingmagazine.com/2022/09/inline-validation-web-forms-ux/
https://smashingmagazine.com/2025/09/ux-strategies-real-time-dashboards/
https://styleguide.mailchimp.com/grammar-and-mechanics/
https://styleguide.mailchimp.com/voice-and-tone/
https://tech.ebu.ch/publications/r095
https://unicode-org.github.io/icu/userguide/format_parse/messages/
https://vercel.com/design/guidelines
https://web.dev/articles/accessible-tap-targets
https://web.dev/articles/inp
https://web.dev/articles/lcp
https://web.dev/articles/optimize-cls
https://web.dev/articles/optimize-lcp
https://web.dev/articles/optimize-long-tasks
https://web.dev/articles/rail
https://web.dev/articles/vitals
https://web.dev/learn/pwa/offline-data
https://www.cs.umd.edu/users/ben/goldenrules.html
https://www.deceptive.design/types
https://www.microsoft.com/en-us/research/publication/guidelines-for-human-ai-interaction/
https://www.nngroup.com/articles/animation-duration/
https://www.nngroup.com/articles/breadcrumbs/
https://www.nngroup.com/articles/confirmation-dialog/
https://www.nngroup.com/articles/dashboards-preattentive/
https://www.nngroup.com/articles/drag-drop/
https://www.nngroup.com/articles/empty-state-interface-design/
https://www.nngroup.com/articles/error-message-guidelines/
https://www.nngroup.com/articles/errors-forms-design-guidelines/
https://www.nngroup.com/articles/filter-categories-values/
https://www.nngroup.com/articles/form-design-white-space/
https://www.nngroup.com/articles/hamburger-menus/
https://www.nngroup.com/articles/how-to-conduct-a-heuristic-evaluation/
https://www.nngroup.com/articles/infinite-scrolling-tips/
https://www.nngroup.com/articles/information-scent/
https://www.nngroup.com/articles/mental-models/
https://www.nngroup.com/articles/mobile-tables/
https://www.nngroup.com/articles/mobile-ux/
https://www.nngroup.com/articles/modal-nonmodal-dialog/
https://www.nngroup.com/articles/ok-cancel-or-cancel-ok/
https://www.nngroup.com/articles/onboarding-tutorials/
https://www.nngroup.com/articles/principles-visual-design/
https://www.nngroup.com/articles/progress-indicators/
https://www.nngroup.com/articles/progressive-disclosure/
https://www.nngroup.com/articles/recognition-and-recall/
https://www.nngroup.com/articles/response-times-3-important-limits/
https://www.nngroup.com/articles/search-visible-and-simple/
https://www.nngroup.com/articles/skeleton-screens/
https://www.nngroup.com/articles/slips/
https://www.nngroup.com/articles/tabs-used-right/
https://www.nngroup.com/articles/ten-usability-heuristics/
https://www.nngroup.com/articles/theory-user-delight/
https://www.nngroup.com/articles/toggle-switch-guidelines/
https://www.nngroup.com/articles/tree-testing/
https://www.nngroup.com/articles/trustworthy-design/
https://www.nngroup.com/articles/ui-copy/
https://www.nngroup.com/articles/usability-metrics/
https://www.nngroup.com/articles/ux-debt/
https://www.nngroup.com/articles/visibility-system-status/
https://www.nngroup.com/articles/why-you-only-need-to-test-with-5-users/
https://www.nngroup.com/videos/fake-copy/
https://www.rfc-editor.org/rfc/rfc9110.html#name-if-match
https://www.sap.com/design-system/btp/dna-design/layouts/workspaces/usage
https://www.w3.org/International/articles/article-text-size
https://www.w3.org/International/questions/qa-date-format
https://www.w3.org/International/questions/qa-html-dir
https://www.w3.org/International/questions/qa-personal-names
https://www.w3.org/TR/WCAG22/
https://www.w3.org/TR/coga-usable/
https://www.w3.org/WAI/ARIA/apg/
https://www.w3.org/WAI/ARIA/apg/patterns/dialog-modal/
https://www.w3.org/WAI/ARIA/apg/patterns/listbox/
https://www.w3.org/WAI/ARIA/apg/patterns/table/examples/sortable-table/
https://www.w3.org/WAI/ARIA/apg/practices/keyboard-interface/
https://www.w3.org/WAI/ARIA/apg/practices/read-me-first/
https://www.w3.org/WAI/WCAG22/Understanding/accessible-authentication-minimum.html
https://www.w3.org/WAI/WCAG22/Understanding/animation-from-interactions.html
https://www.w3.org/WAI/WCAG22/Understanding/audio-control.html
https://www.w3.org/WAI/WCAG22/Understanding/captions-prerecorded.html
https://www.w3.org/WAI/WCAG22/Understanding/consistent-help.html
https://www.w3.org/WAI/WCAG22/Understanding/consistent-identification.html
https://www.w3.org/WAI/WCAG22/Understanding/content-on-hover-or-focus.html
https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
https://www.w3.org/WAI/WCAG22/Understanding/dragging-movements.html
https://www.w3.org/WAI/WCAG22/Understanding/error-prevention-legal-financial-data.html
https://www.w3.org/WAI/WCAG22/Understanding/error-suggestion.html
https://www.w3.org/WAI/WCAG22/Understanding/focus-appearance.html
https://www.w3.org/WAI/WCAG22/Understanding/focus-not-obscured-minimum.html
https://www.w3.org/WAI/WCAG22/Understanding/focus-order.html
https://www.w3.org/WAI/WCAG22/Understanding/identify-input-purpose.html
https://www.w3.org/WAI/WCAG22/Understanding/label-in-name.html
https://www.w3.org/WAI/WCAG22/Understanding/labels-or-instructions.html
https://www.w3.org/WAI/WCAG22/Understanding/language-of-page.html
https://www.w3.org/WAI/WCAG22/Understanding/motion-actuation.html
https://www.w3.org/WAI/WCAG22/Understanding/no-keyboard-trap.html
https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html
https://www.w3.org/WAI/WCAG22/Understanding/on-input.html
https://www.w3.org/WAI/WCAG22/Understanding/pause-stop-hide.html
https://www.w3.org/WAI/WCAG22/Understanding/pointer-cancellation.html
https://www.w3.org/WAI/WCAG22/Understanding/redundant-entry.html
https://www.w3.org/WAI/WCAG22/Understanding/reflow.html
https://www.w3.org/WAI/WCAG22/Understanding/resize-text.html
https://www.w3.org/WAI/WCAG22/Understanding/status-messages.html
https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum.html
https://www.w3.org/WAI/WCAG22/Understanding/text-spacing.html
https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html
https://www.w3.org/WAI/WCAG22/Understanding/timing-adjustable.html
https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html
https://www.w3.org/WAI/tutorials/images/
https://www.w3.org/WAI/tutorials/images/complex/
https://www.w3.org/community/reports/design-tokens/CG-FINAL-format-20251028/
https://www.youtube.com/watch?v=3OxMNHG4usM

