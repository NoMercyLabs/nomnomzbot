# Good screens: 500 design rules in plain words

This is the listening version of the Sleak master list. It is for Stoney and aaoa.
It holds the same 500 rules as the full list. Here they are in plain words, with no links and no codes.
The full list, with sources, is in the file "sleak principles master list".

## What this list is

Sleak is our design guide. It helps people and agents build good screens.
We want Sleak to be the best design guide there is.
To get there, we collected 500 rules for good screens and a good experience.
The rules come from respected design guides, accessibility rules, research and one video about the screens people forget to design.
Each rule says what to do, why it helps, and how to check it.
Each rule also says if Sleak already has it.

## How much Sleak already has

Sleak already has 107 of the 500 rules.
Sleak has part of 86 more.
Sleak does not have 307 of them yet.

## The biggest gaps, most valuable first

1. Screens that are not in their happy state. Loading, empty, errors, things that half work, and text that is too long.
2. Tables, search, filters, pages of results, and acting on many items at once.
3. Forms. When to show errors, how to recover from them, and how to handle dates, passwords and file uploads.
4. Live data. Show how fresh the data is. Do not move things while the person points at them. Show when the connection is lost.
5. Finding your way. Clear navigation, knowing where you are, and links that keep their state.
6. Trust. No tricks that push people into choices. Honest consent and private defaults.
7. Speed as part of the experience. The page must feel fast and must not jump.
8. Other languages and regions. Longer words, right to left text, plurals, dates, numbers and time zones.
9. Charts and dashboards.
10. Keyboard use and focus. Every part works without a mouse, and focus is always visible.
11. Notifications. The right kind of message for each cause, and not too many.
12. How people think. Well known rules about memory, attention and choice, used as a review lens.
13. Touch and gestures. Every gesture also has a plain button.
14. First use, help, settings and a quick command search.
15. Measuring the experience, and a fixed way to review a design.
16. Live stream overlays. Safe edges, text that reads at a glance, and alerts that do not flash too much.
17. Features that use artificial intelligence. Say what it can do, let people correct it, and show where answers come from.
18. Sound, and small parts that are missing, such as edit in place, copy buttons, and hidden versus disabled controls.

## Questions for Stoney and aaoa to settle

The experts disagree on six things. We must pick one answer for each.

1. Space between lines of body text. One expert says a little less space. Sleak now says a little more.
2. When to show a loading spinner. One guide says wait a short moment and keep it up a bit longer. The video says wait half a second and keep it up at least a fifth of a second.
3. How things move when they leave the screen. Some guides say speed up as it leaves. Sleak now says never use that kind of movement.
4. When to check a form field. One guide says only when the person sends the form. Others say when the person leaves the field.
5. Which fields to mark. One guide marks the optional fields. Others mark the required fields with a star.
6. Consent buttons. Accept and decline must look equally strong. That breaks Sleak's rule that only one button stands out.

## How each rule reads

Each rule has a short name, what to do and why, how to check it, and if Sleak has it.
## Part A. Foundations of hierarchy

This part is about how to show what matters most on a screen, so people see it first.

### 1. One star per group
Give each group of things one element that people see first. Make the others clearly second or third. When everything has the same weight, people must search for the point.
How to check: Blur the screenshot and count the elements with top weight in each group. The count must be one.
Sleak has part of this.

### 2. Quiet the rest to lift the main thing
Make the important item stand out by softening its neighbors. Use lighter weight, lower contrast or a smaller size for them. When everything gets louder, nothing stands out.
How to check: Look at each secondary item. It must use a quieter text color or a lighter weight than the main content.
Sleak has part of this.

### 3. Rank with more than one signal
Each level of text must differ from the next level in at least two ways. The ways are size, weight and color. If you use a heavy weight, lower the contrast a little to balance it. Size alone gives huge text and wasted space.
How to check: Compare each text level with the next one. At least two of size, weight and color must differ.
Sleak has part of this.

### 4. Look and outline are separate
Pick heading levels for the structure of the page. Pick the look by the job of the text. A section title can look small and still be a high heading level. This keeps the outline correct for screen readers and keeps the page from shouting.
How to check: Heading levels run in order, with one top heading. The size comes from a text style, not from the heading level.
Sleak has part of this.

### 5. Top and start for what matters
Put the main action and the key facts in the first screenful. Place them at the top and at the start side, where people begin reading. People read from top to bottom and from the start edge.
How to check: On a small laptop screen and a small phone screen, the main action and the key value show without scrolling.
Sleak does not have this yet.

### 6. Labels are a last resort
Leave out a label when the format already shows what the value is. Otherwise, join label and value into one phrase, like "twelve left in stock". Rows of label then value make every piece the same weight.
How to check: Find each row of label and value. Each one must have a reason, or become one phrase.
Sleak does not have this yet.

### 7. Weight the part people scan for
On a dashboard, make labels quieter than values. People scan for the numbers. On a spec page, people scan for the label. So make the label darker there, and the value only slightly lighter.
How to check: Dashboard labels have less contrast than their values. Spec labels are not lighter than their values.
Sleak does not have this yet.

### 8. The squint test
Blur your eyes or the screenshot. The order of importance must still show. Blur removes detail and leaves only the hierarchy.
How to check: Apply a medium blur to a screenshot. The first three things you see match the order you planned.
Sleak already has this.

### 9. Main task in three seconds
People must find the main task within three seconds. Cover everything except one element. That element must be the main task. If people must search, the hierarchy failed.
How to check: Run a thumb test and a five second test with one person who has not seen the screen.
Sleak already has this.

### 10. Space raises rank
Give more empty space around the more important blocks. An element with room around it draws the eye.
How to check: The main block has more space around it than any secondary block in the same view.
Sleak does not have this yet.

### 11. About three text sizes
Use about three text sizes on one screen. Add one more only for big numbers where data needs it. More sizes blur the path the eye follows.
How to check: Count the different text sizes in the visible screen. More than four is a flag.
Sleak does not have this yet.

### 12. Stand out, but with restraint
Make the critical content and the key action look different from the rest. Do it for at most one item per group. Never use color alone or motion alone to do it. Too much emphasis makes things fight each other and look like ads. Designers call this the Von Restorff effect.
How to check: Each group has one emphasized item. It still stands out in grayscale and with reduced motion turned on.
Sleak has part of this.

### 13. Do not look like an ad
Do not give important content the size, place or style of an ad. That means no top banner look and no right side column look. People learn to skip ads. They call this banner blindness.
How to check: Key content does not sit in a standard ad size slot. It is not a lone loud box in a side column.
Sleak does not have this yet.

### 14. Same job, same look
Style things with the same job in the same way. Make things with different jobs look different. A badge must never look like a button. Similar looks tell people that things work alike.
How to check: List all clickable and non clickable chips. No non clickable item uses the button style.
Sleak already has this.

### 15. Choose one personality
Decide the tone once. Decide the typeface, the corner roundness, the color warmth and the voice of the words. Then use them everywhere. A mix of personalities looks confused.
How to check: Corner sizes, font families and the voice of the copy all follow one written personality statement.
Sleak does not have this yet.

### 16. Brand in the details, not in loud areas
Show the brand through small touches. Examples are an accent border, a custom bullet or a decorated background. Do not paint big areas in loud brand color. This gives personality without noise, and keeps the main action easy to read.
How to check: No loud brand colored block is larger than the main button, unless it does a real job.
Sleak does not have this yet.

### 17. Remove until it breaks
Take away each element that does not help a user goal. Stop when one more removal would hurt how the screen works. Every extra element competes with the useful ones.
How to check: For each element, name the task it supports. Delete the ones with no task.
Sleak has part of this.

### 18. Minimal is not the same as simple
Do not remove labels, key information or options just to look clean. Too much removal makes a design vague and hard to use.
How to check: Run a usability test. Users must still find every option they need.
Sleak already has this.

### 19. Pretty is not proof
Test the polished design for usability problems. Do not take good looks as proof that it works. Attractive designs feel easier, and that hides flaws from testers. This is called the aesthetic usability effect.
How to check: Run task tests on the polished build and write down each failure.
Sleak does not have this yet.

### 20. Design with real content
Build mockups from real or realistic content. Use real names, real lengths and real counts. Remove placeholder Latin text before the middle stage of design. Fake copy hides problems that show up when real content behaves differently.
How to check: Search the design files and test data for the placeholder text. There must be none in middle or high detail work.
Sleak does not have this yet.

### 21. Delight sits on top of usability
Add delight only to flows that already work well. Delight means playful copy, mascot moments or celebration motion. First give people a flow with no friction. That is the deepest kind of delight. Fun on top of a weak product feels like a gimmick.
How to check: Each delight item names a flow that already passes its usability checks.
Sleak does not have this yet.

## Part B. Layout and spacing

This part is about how much space to use, where to put things, and how to group them.

### 1. One spacing scale, tokens only
Take every margin, padding and gap from one scale of named steps. For example, use steps from two up to ninety six pixels. Fixed choices keep the design consistent and make decisions fast.
How to check: Search the styles for spacing values that are not on the scale. None are allowed.
Sleak already has this.

### 2. Base four, mostly eight
Build spacing on a base of four pixels. Use multiples of eight for most gaps. Use two, four and twelve only in compact interfaces. Predictable math keeps parts aligned.
How to check: Read the computed padding and gap values. They are multiples of four.
Sleak already has this.

### 3. Gap size shows the group level
Use small gaps inside a component, from zero to eight pixels. Use medium gaps between components, from twelve to twenty four pixels. Use large gaps between page sections, from thirty two to eighty pixels. The size of a gap tells people how the things are grouped.
How to check: Gaps inside parts are smaller than gaps between parts. Those are smaller than gaps between sections.
Sleak has part of this.

### 4. Related things sit closer
Put related items closer together than unrelated items. Space repeating items the same way. Empty space is the strongest cue for grouping.
How to check: For any element, the gap to its own group is smaller than the gap to the next group.
Sleak already has this.

### 5. Headings attach to what follows
Make the space above a heading larger than the space below it. With equal space, people cannot tell which content the heading owns.
How to check: For each heading, the margin above is larger than the margin below.
Sleak does not have this yet.

### 6. Start with too much space
Begin with generous spacing, then tighten until it fits. Do not begin dense. It is easier to judge removal of space than addition of space.
How to check: Each dense area has a stated reason, like a data table or a developer tool.
Sleak does not have this yet.

### 7. Do not fill the whole screen
Give forms, text and card groups a maximum width. Do not stretch them across the whole window. Very wide layouts make reading and scanning hard.
How to check: On a wide desktop screen, every form, text block and card group has a maximum width.
Sleak has part of this.

### 8. Keep the rhythm, break it on purpose
Repeat even spacing. Break the pattern only for a clear reason, like emphasis. Adjust by eye when the math looks wrong. Rhythm helps scanning. The weight of a shape can also make space look different from what it measures.
How to check: Each spacing exception has a written reason.
Sleak does not have this yet.

### 9. Step spacing down on small screens
On smaller screens, move one or more steps down the same scale. For example, go from twenty four to twelve. Do not shrink by a percent. Percent scaling does not work well for spacing.
How to check: The same slot uses a smaller step on a tablet screen than on a wide desktop screen.
Sleak does not have this yet.

### 10. A column grid for each screen size
Use a column grid for each screen size. For example, four, eight and sixteen columns. Keep the outer margins fixed, from sixteen to twenty four pixels. A shared structure lines up content across views.
How to check: Content edges snap to column lines at each screen size.
Sleak does not have this yet.

### 11. Size by content, not by column fraction
Give fixed purpose parts, like sidebars and forms, a set width. Let the main area stretch. Forcing everything into equal columns gives awkward widths.
How to check: Sidebar and form widths are named steps, not default column fractions.
Sleak does not have this yet.

### 12. Space before boxes and lines
Group with empty space first. Use a shared background second. Use a border last. Do not put a box around every group. Too many boxes and lines make noise.
How to check: Count the borders and boxed groups in a view. Each one has a reason.
Sleak already has this.

### 13. Indent to show what belongs where
Show that an item belongs under another by indenting it. Do not add a new container. Indenting shows hierarchy with no extra decoration.
How to check: Nested settings and sub items use one indent step from the spacing scale.
Sleak does not have this yet.

### 14. Connect things that depend on each other
Link items that depend on each other. Use a shared color, a line or an arrow. Items that are visibly connected look more related than items that are only near each other.
How to check: Steps in a sequence and linked cards show a visible connector.
Sleak does not have this yet.

### 15. No full width section dividers
Separate sections with space or with a change of surface. If you need a line, keep it inside the content column. Full width lines chop the page and add noise.
How to check: There are zero or one section lines per page. No line touches the edge of a rounded card.
Sleak already has this.

### 16. Let the layout flow
Avoid fixed widths and heights. Let content flow. Images should never be wider than their space and keep their shape. Fixed sizes break at unknown screen widths and large text sizes.
How to check: Search for fixed pixel widths and heights on content containers.
Sleak already has this.

### 17. A short list of picture shapes
Limit media and cards to a short list of shapes. Use square, three by two, four by three, sixteen by nine and two by one. Few shapes keep grids tidy.
How to check: All image and card shapes are on the list.
Sleak does not have this yet.

## Part C. Typography

This part is about how to set text so it is easy to read: size, spacing, weight and style.

### 1. Type sizes by role
Take every text size from one scale. Start from a sixteen pixel base and a fixed ratio. Name each step by its role. Random sizes destroy hierarchy.
How to check: All computed text sizes belong to the scale.
Sleak already has this.

### 2. Body text size floors
Set product body text at fourteen pixels or more. Sixteen to eighteen is better. Long reading text should be at least sixteen pixels. Body text on a phone web page should also be at least sixteen pixels. Readable sizes cost the reader less effort.
How to check: Compare the computed sizes of each text role with these floors.
Sleak already has this.

### 3. Smallest allowed sizes
Never go below the smallest sizes of each platform. Apple sets eleven points on its phones and ten points on its computers. For the web, Sleak uses twelve pixels as a house rule. Apple does not set that web number. Use these small sizes only for side notes and fine print.
How to check: Flag any computed size below the platform minimum.
Sleak has part of this.

### 4. Line length
Keep lines of body text at about forty five to seventy five characters. Start near fifty five. Keep side text at thirty five to forty five characters. Headings may break this rule. Very long lines make it hard to find the next line.
How to check: Count characters per line on text paragraphs. The body maximum width is set in character units.
Sleak already has this.

### 5. Line height paired with size
Define each text style as a pair of size and line height. For example, fourteen with twenty, or sixteen with twenty four. Use about one point four to one point six for body text. Use about one point one to one point two five for large display text. Give wide lines more. Experts disagree here. One well known typography author says one point two to one point four five. Sleak says one point five to one point six. Pick one value for each text style.
How to check: Every text style has both values. The body line height has no unit.
Sleak has part of this.

### 6. Tight line height only on short lines
Use a line height under one point two only where height is tight. Use it only for text of one or two lines. Tight spacing over three or more lines is hard to read.
How to check: Any element with a line height under one point two never wraps past two lines.
Sleak does not have this yet.

### 7. Few weights, no thin small text
Use about three weights. These are regular, medium or semibold, and bold. Do not use a weight lighter than regular on text smaller than twenty four pixels. Thin strokes fail at small sizes.
How to check: No text under twenty four pixels has a weight under four hundred.
Sleak already has this.

### 8. Bold is scarce
Bold only short spans. Never bold a whole paragraph. Never combine bold with italic. Too much bold cancels the emphasis.
How to check: No paragraph is fully bold. Very heavy weights appear only at heading size.
Sleak does not have this yet.

### 9. Emphasize with weight in sans serif
In plain, sans serif interface text, show emphasis with weight. Keep italic for titles, terms and captions. Italic is weak in sans serif fonts.
How to check: Emphasis spans use weight and not italic.
Sleak does not have this yet.

### 10. Small heading steps, few levels
Make headings inside content only a little larger than body text. The ratio should stay under two. Use at most three heading levels in a view, and two if you can. Space and restraint show structure better than size.
How to check: Measure the heading to body size ratio and the number of heading levels in the view.
Sleak does not have this yet.

### 11. Headings are short signposts
Keep headings to one line. Use sentence case. Align them to the start. Do not underline them and do not split words with hyphens. Long and decorated headings slow scanning.
How to check: Headings fit on one line at desktop width, and hyphenation is off.
Sleak has part of this.

### 12. All capitals: one line, with spacing
Use all capital letters only for one line labels and short captions. Add a little extra space between the letters, from five to twelve hundredths of the text size. Capitals slow reading and need air.
How to check: Capital text sits on one line and has extra letter spacing.
Sleak has part of this.

### 13. Letter spacing follows size
Leave letter spacing at zero for body text. Tighten it for large headlines. Loosen it only for tiny text and capitals. Fonts are already spaced for body sizes.
How to check: Body letter spacing is zero. Display text has zero or tighter spacing.
Sleak already has this.

### 14. Align running text to the start
Align paragraphs to the start edge. Center at most three short lines. Do not justify body text. Centered and justified blocks have ragged or uneven edges that tire the eye.
How to check: No centered block is longer than three lines. No justified text appears without automatic hyphenation.
Sleak already has this.

### 15. Hyphenation depends on context
Turn hyphenation off in headings. Leave it optional in start aligned text. Turn it on for justified text and narrow columns. In short text, hyphens cause more problems than they solve.
How to check: Headings have hyphenation off. Justified text has it on.
Sleak does not have this yet.

### 16. Underline and link color are reserved
Do not underline text that is not a link. Do not color text like a link when it is not one. People click on what looks like a link.
How to check: Only links carry the link color or an underline.
Sleak has part of this.

### 17. Align mixed sizes on the baseline
When text of different sizes sits on one line, align it by the baseline. Do not align by the vertical center. Centered mixed text looks misaligned.
How to check: Inline pairs of different sizes use baseline alignment.
Sleak does not have this yet.

### 18. Two font families at most
Use one or two typefaces, plus one monospace face for code. If the brand allows, prefer the system font. This keeps the design consistent and gives it a native feel.
How to check: At most two text families plus one monospace family are loaded.
Sleak already has this.

### 19. Survive text scaling to two hundred percent
Use relative units so text can grow to two hundred percent with no clipping. Let rows that had one line grow to more lines. People with low vision enlarge text without extra tools. This follows the Web Content Accessibility Guidelines.
How to check: Set the root text size to two hundred percent. No text is clipped or overlapping.
Sleak already has this.

### 20. Calm type in tools, bold type in marketing
Inside the product, use fixed heading sizes and a small ratio. On marketing pages only, use fluid headings with a large ratio. Product screens need stable density. Marketing needs impact.
How to check: App pages use fixed heading styles. Only marketing pages use fluid headings.
Sleak has part of this.

### 21. Metrics get their own style
Give key numbers their own text style. Make it bolder and larger than body text, with a quiet label. People scan the numbers first on a dashboard.
How to check: Key number values use one metric style that differs from the heading styles.
Sleak does not have this yet.

### 22. Running text stays neutral
Keep body text in a neutral color. Use color in text only for links, status and code. Colored text becomes a signal.
How to check: Text colors outside links, status and code all resolve to neutral colors.
Sleak has part of this.

### 23. Dark gray, not pure black
Use a dark tinted gray for body text. Do not use pure black on pure white. Pure black on white glares on screens.
How to check: No text color is exactly pure black on a pure white background.
Sleak already has this.

### 24. Equal width digits where numbers line up
Use equal width digits in tables, timers, prices and any number that changes. Digits of different widths make columns ragged and make live numbers jitter.
How to check: Number cells in tables and live counters use equal width digits.
Sleak does not have this yet.

### 25. Balance short headings, avoid lone words
Balance the line breaks of headings. Make short paragraphs avoid a single word on the last line. A lone word on the last line of a heading looks broken.
How to check: Headings use balanced wrapping.
Sleak does not have this yet.

## Part D. Color and contrast

This part is about how to use color with meaning, and how to keep text and controls easy to see for everyone.

### 1. Scarce accent
Use the full strength accent color on one focal point per view. In rare cases use it on two. Use it for the single most important task. Emphasis works only when it is scarce.
How to check: Count the full accent elements in a view. Four or more is a high problem.
Sleak already has this.

### 2. Three color tiers
Use a primary accent color. Use light tints of it, at eight, twelve and twenty four percent strength, for selected, hover, focus and progress only. Use neutral colors for everything else. Tiers keep the meaning of color predictable.
How to check: Each use of the accent maps to one tier and one allowed purpose.
Sleak already has this.

### 3. Define the palette up front
Define eight to ten grays. Define five to ten shades for each hue, on a scale from one hundred to nine hundred. Pick only from them. Colors chosen on the spot drift apart.
How to check: All colors in code resolve to palette values.
Sleak has part of this.

### 4. Color roles, not raw codes
Refer to colors by their role. Roles are background, layer, border, text, link, icon, focus and status. A theme swaps the values and the names stay. This makes dark mode and rebrands simple.
How to check: Search the code. No raw color codes appear outside the color files.
Sleak already has this.

### 5. Do not repurpose a color token
Use each color token only for its stated role. A border color never colors text. A text color never fills a background. Misused tokens break in other themes.
How to check: Audit token use by style property.
Sleak does not have this yet.

### 6. Status colors have one meaning
Keep info, success, warning and danger colors for status only. Give each a fixed icon. Never reuse a status color for decoration. Consistent meaning builds trust.
How to check: Status colors appear only in status elements, each with its icon.
Sleak has part of this.

### 7. Neutrals carry the brand hue
Tint every neutral gray a little with the accent hue. Use about six to fifteen percent saturation. Drive it from one shared hue variable. Grays with the wrong hue look dirty next to the brand color.
How to check: Every non gray neutral has the accent hue.
Sleak already has this.

### 8. Shift hue, keep color strength
Make lighter and darker shades by shifting toward a nearby hue and keeping the color strength. Do not mix with pure black or pure white. Shades that change only in lightness look washed out.
How to check: Light tints and dark shades keep visible color strength in a perceptual color model.
Sleak already has this.

### 9. No gray text on colored backgrounds
On a colored fill, use text in the same hue, or white with some transparency. On accent tints, use full strength text. Gray looks dead on color and often fails the contrast rules.
How to check: Text on colored fills uses a hue matched color and passes four and a half to one contrast.
Sleak has part of this.

### 10. Accessible does not mean dull
Reach contrast by flipping the scheme. Use dark colored text on a light tint of the same hue. Do not gray out the color. The color stays vivid and still passes.
How to check: Colored badges and alerts pass four and a half to one contrast without gray text.
Sleak does not have this yet.

### 11. Text contrast thresholds
Text smaller than twenty four pixels needs a contrast ratio of at least four and a half to one. The same holds for bold text smaller than eighteen and a half pixels. Larger text needs at least three to one. Do not round the ratios. Four point four nine nine fails. These are the AA level of the accessibility rules.
How to check: Script each text node. If the ratio is under four and a half, the text must be large enough to qualify.
Sleak already has this.

### 12. Two contrast methods, on real pixels
Pass both the accessibility rules and the Advanced Perceptual Contrast Algorithm target for the role. Measure on the pixels as painted, in the real light or dark mode. Color tokens can lie after transparency, inheritance and overlays.
How to check: Sample rendered pixels in a browser and compute both scores.
Sleak already has this.

### 13. Placeholder, hover and tooltip text count
Hold placeholder text to the same contrast rules as other text. Hold text that shows on hover or focus to them too. Pale placeholders are a common failure.
How to check: Measure placeholder and tooltip text against their backgrounds.
Sleak has part of this.

### 14. Contrast exemptions are narrow
Skip contrast checks only for controls that are truly inactive, for pure decoration and for required logos. A low contrast style choice is not an exemption. Authors often claim exemptions that do not apply.
How to check: Each low contrast element is disabled, decorative or a logo.
Sleak has part of this.

### 15. Controls and states need three to one
Give control edges, checkbox ticks, toggle tracks, focus rings and selected states at least three to one contrast against their neighbors. Users must find controls and read their state.
How to check: Measure each control state graphic against the color next to it.
Sleak already has this.

### 16. Never color alone
Pair every color coded meaning with text, an icon, a shape or an underline. This covers error, required, status, selection, chart series and links. Color blind people and black and white screens lose a color only signal.
How to check: View the screen in grayscale. Every state is still clear.
Sleak already has this.

### 17. Inline links need more than color
Underline links in body text. Or give them three to one contrast against the surrounding text, plus an underline on hover and focus. Color blind people cannot find links that use color alone.
How to check: Measure the link color against the body text and check for the underline.
Sleak already has this.

### 18. State colors move in measured steps
Derive hover, selected and active colors from the base color in fixed steps. Use the same logic in every component. Predictable states make the product feel like one system.
How to check: State colors for all components follow the same step sizes.
Sleak does not have this yet.

### 19. Selected is not the same as focused
Use one look for selected and a separate focus ring. When both apply, show both. Keyboard users need to see where focus is and what is selected at the same time.
How to check: An item that is selected and focused shows both looks.
Sleak does not have this yet.

### 20. Disabled looks inactive
Show disabled controls in the neutral gray family. They must not change on hover or focus. Keep them visible enough to notice, with a low contrast target. Gray means inactive. Invisible disabled controls hide options.
How to check: Disabled controls use the disabled color and ignore hover.
Sleak has part of this.

### 21. Nested surfaces must differ visibly
In light themes, alternate the layer colors. Avoid mid gray fills. Keep nested surfaces more than one tone step apart. Close tones blend together. The step number came from an unverified source, so treat it as a lead and not as a fact.
How to check: Nested surfaces show a visible difference in a screenshot.
Sleak does not have this yet.

### 22. Color meaning differs by culture
Check what status colors mean in your target markets. Always back them with a text label. Red means danger in some cultures. In others it means luck or gain.
How to check: Every colored state has a label.
Sleak does not have this yet.

### 23. Test every theme and contrast mode
Give light and dark values for every custom color. Run contrast checks in light, dark and increased contrast modes. Include hover, active, disabled and placeholder states. A pass in light mode does not carry over to dark mode.
How to check: The contrast script runs once for each theme.
Sleak has part of this.

### 24. Dark mode is designed, not inverted
For dark mode, slide each color role along its range. Keep the lightness order of each surface. Do not invert the colors. Inversion breaks color strength and contrast.
How to check: Dark colors are mapped by hand, not computed by inversion.
Sleak already has this.

### 25. Higher is lighter in dark mode
In dark themes, make each raised layer lighter than the layer below it. Never darker. Shadows are hard to see on dark surfaces, so lightness shows height.
How to check: Each nested dark layer is lighter than its parent.
Sleak already has this.

### 26. No pure white blocks in dark screens
Do not place pure white fills in a dark theme. Do not place images with white backgrounds there without softening them. Bright patches glare.
How to check: No pure white fill appears in the dark theme.
Sleak does not have this yet.

### 27. Follow the system theme by default
Follow the light or dark setting of the device by default. Add an override in the app only when users need it, and save it. Conflicting settings confuse people.
How to check: The first load matches the device theme.
Sleak does not have this yet.

### 28. Simulate color vision differences
Review every screen and chart with simulations of the main kinds of color blindness. Do not use red against green, or blue against orange, as the only difference. About one in twelve men has a color vision difference.
How to check: Take screenshots with the browser's vision simulation for each kind. Every state still shows.
Sleak does not have this yet.

### 29. Survive forced colors
Test in the Windows high contrast mode. Use transparent outlines and borders, so controls and focus rings stay visible. Forced colors remove backgrounds and shadows. Custom focus styles can vanish.
How to check: Turn on forced colors in the browser. Every control edge and focus ring stays visible.
Sleak does not have this yet.

### 30. Design in grayscale first
Settle the hierarchy in black and white before you add color. Then color supports a structure that already works.
How to check: The grayscale version passes the squint test.
Sleak already has this.

### 31. Three tiers of design tokens
Keep three tiers of tokens. First, raw values, like a named blue shade. Second, meaning names that point to the raw values, like the link text color. Third, optional component names that point to the meaning names. Components never use raw values directly. With this, a theme or a rebrand changes one mapping and not every component.
How to check: Every color, space and corner size in component styles resolves through a meaning name.
Sleak has part of this.

### 32. Declare the color scheme
Tell the browser that the page supports light and dark. Do it in the page head before any stylesheet loads. Then native form controls, scrollbars and the page background match the active theme. Without it, dark themes ship white scrollbars and light date pickers, and show a white flash before styles load.
How to check: In dark mode, native selects, date inputs and scrollbars look dark. The declaration is in the head, before the styles.
Sleak does not have this yet.

### 33. No flash of the wrong theme
Decide the saved or system theme before the first paint. Do not wait until the page is built in the browser. A white flash when a dark theme loads is jarring and looks broken.
How to check: Reload the page in dark mode with a slow network and record the first frame. It is dark.
Sleak does not have this yet.

### 34. Dark gray, not black, for dark surfaces
Use dark gray for the base dark surface. Do not use pure black. Then raised layers can get lighter, and shadows still show. Material's default dark theme does this because shadows read better and light text strains the eyes less.
How to check: The base dark surface color is not pure black.
Sleak has part of this.

## Part E. Shape, depth, icons and imagery

This part is about rounded corners, shadows, layers, icons and pictures.

### 1. Concentric corner radius
For a nested rounded shape, set the inner corner radius to the outer radius minus the padding. Count the border as padding. Never go below zero. Do this at every nesting level and for each corner. Equal radii with padding make the inner corner look fat.
How to check: For each nested rounded pair, compute outer radius minus padding. Equal radii with padding above zero is a high problem.
Sleak already has this.

### 2. Text follows the corner
In a card with corner radius R, put the last text baseline R from the side and R above the bottom. Text that ignores the curve of the corner looks misplaced.
How to check: Measure the corner offset on the rendered pixels.
Sleak already has this.

### 3. A small elevation scale
Use four levels of height. They are sunken, default, raised and overlay. Give each a matching surface color and shadow. A small set keeps depth coherent.
How to check: No shadow value exists outside the named shadows.
Sleak has part of this.

### 4. Raise for emphasis, not for grouping
Use raised height for items that move or for one focal point. Group content with space or a border instead. Shadows everywhere flatten the hierarchy.
How to check: Count the shadowed cards in a view. A few at most.
Sleak does not have this yet.

### 5. Overlays are few
Keep overlay height for modals, menus, popovers and one floating toolbar. Merge floating buttons into one toolbar. Many floating layers clutter the screen.
How to check: At most one floating toolbar per view.
Sleak does not have this yet.

### 6. Named stacking layers
Give every layer a named stacking order. For example, navigation at two hundred, dialog at three hundred, popup at four hundred, modal at five hundred ten, flag at six hundred and tooltip at eight hundred. Stable stacking ends the fights over layer numbers.
How to check: Search the styles for stacking values that do not come from the named ones.
Sleak already has this.

### 7. One light source, two part shadows
Use one light direction. Build each shadow from a soft wide part and a tight sharp part. Let the offset grow with the height. This gives believable depth.
How to check: All shadow styles share one direction. The offset grows with the level.
Sleak does not have this yet.

### 8. Edges that must show reach three to one
Replace decorative borders with space, shadow or a surface change. Keep a three to one border where the edge carries meaning, as on inputs and controls. Fewer borders reduce noise. Needed edges must stay visible.
How to check: Input and control borders pass three to one contrast.
Sleak has part of this.

### 9. Show that content scrolls underneath
Give a sticky header a divider or a small shadow only when content scrolls under it. This signals hidden content without permanent decoration.
How to check: Scroll a long page. The header divider appears only after scrolling starts.
Sleak does not have this yet.

### 10. Opaque behind text, see through only for context
Put dense text on solid or thick surfaces. Use see through and frosted layers only for light, functional layers. See through surfaces trade contrast for orientation.
How to check: Text over see through surfaces passes contrast on both bright and dark backdrops.
Sleak does not have this yet.

### 11. One icon system
Decide the icon style once. Choose filled or outline, one stroke width, one corner style and one set of sizes, like twelve, sixteen, twenty, twenty four and thirty two. Ship them as scalable vector files. Mixed icon sets look unconsidered.
How to check: Audit the rendered icons for size set, stroke width and file format.
Sleak already has this.

### 12. The icon matches its text
Match the icon weight to the text next to it. Use fixed size pairs, like a sixteen pixel icon with fourteen pixel text. Center the icon on the text. This gives optical balance.
How to check: Icon plus text pairs use the documented size pairs.
Sleak has part of this.

### 13. Label icons, drop useless ones
Pair icons with text labels unless the meaning is universal. Remove icons that a label explains better. Unclear symbols cost people time.
How to check: Each icon only control uses a standard symbol with an accessible name and a tooltip.
Sleak has part of this.

### 14. Icons are neutral and use color tokens
Color icons with icon color tokens that match the text next to them. Do not put the accent color on decorative icons. Accent on icons spends scarce emphasis.
How to check: Icon colors come from tokens. Icons that inform pass three to one contrast.
Sleak already has this.

### 15. Center glyphs by eye
Add padding to uneven symbols, like play buttons and arrows, so they look centered. A symbol that is centered by math can look off.
How to check: Review icon buttons with uneven symbols by eye.
Sleak has part of this.

### 16. Do not scale small icons up
For large decorative use, use an icon tile or an illustration. Do not blow up a small sixteen pixel symbol. Scaled strokes look heavy.
How to check: No icon renders above thirty two pixels without a tile.
Sleak does not have this yet.

### 17. Icon button shape
Make icon only buttons square or round. Give buttons with icon and text about half the padding on the icon side. Drive all buttons from one icon size value and one vertical padding value. Consistent shape looks intentional.
How to check: Measure the rendered padding on every button variant.
Sleak already has this.

### 18. Good images at the right size
Use good photography. Never scale a small image up. Show images at or below their natural size. Poor pictures undermine the whole design.
How to check: The rendered size is at or below the natural image size times the screen density.
Sleak does not have this yet.

### 19. Text over images passes at the worst pixel
Put a dark layer, overlay or text container behind text on images. Then the lightest and darkest parts of the image both pass contrast. Photo brightness varies.
How to check: Measure contrast at the worst pixel under the text.
Sleak already has this.

### 20. Design for bad uploads
Constrain user pictures with fixed shapes, cropping that fills the box, and a fallback. Test very wide, very tall and tiny images. You do not control what users upload.
How to check: Upload a very wide image, a very tall image and a tiny square image. The layout holds.
Sleak does not have this yet.

### 21. Assets for every screen density
Ship photos in one, two and three times sizes, or use a set of sources for each. Use scalable vector files for icons and flat art. Otherwise pictures look pixelated on dense screens.
How to check: Audit the assets for source sets and file format.
Sleak does not have this yet.

### 22. Images have a purpose and a style
Use an image only when it informs or helps people find their way. Keep one illustration style and one photo style across the product. Decorative stock images add load and noise. Give each image a text description, or an empty one when it is decorative.
How to check: Each image has a stated purpose and a text description, or an empty description when decorative.
Sleak does not have this yet.
## Part F. Buttons, dialogs and other controls

This part is about the things people click, tap and type into. It covers buttons, links, switches, tabs, dialogs, tooltips, inline editing and copy buttons.

### 1. Give buttons three weights

Use a solid button for the main action. Use an outlined button for the second choice. Use a plain text button for the least important choice. Make the difference clear even for people who cannot see color. Do not use a light gray fill for the second choice, because gray looks disabled.

How to check: Turn the screenshot to grayscale and confirm you can still rank the three weights.

Sleak already has this.

### 2. One main button per group

Show one main button on each page or group. Make the other buttons second or third weight. Two main buttons compete, and people cannot tell which step comes next.

How to check: Count the main buttons in each group. The count must be at most one.

Sleak already has this.

### 3. Name buttons with a verb and a thing

Label each button with a clear verb and the thing it acts on, in two to four words. For example, write "Delete folder". Use the same label for the same command everywhere. Specific labels remove doubt about what will happen.

How to check: Search the screens for button labels like "OK", "Submit", "Yes", "No" and "Click here".

Sleak already has this.

### 4. A toggle button names what it does next

Label a toggle button with the action it will do now. For example, show "Pause" while music plays. Label a switch with the setting it controls, not with its state. People often mix up the current state and the next state.

How to check: Read the label of every toggle button and every switch.

Sleak does not have this yet.

### 5. Three dots mean more input follows

End a label with three dots when it opens a dialog that asks for more. For example, write "Rename" followed by three dots. Also use the three dots for work in progress, like "Saving". The label then predicts what a click does.

How to check: Menu items that open a dialog end with the dots. Items that act at once do not.

Sleak does not have this yet.

### 6. Links go places, buttons do things

Use a real link for moving to another page. Use a button for an action. Then middle click, control click and right click all work as people expect.

How to check: Middle click every navigation item. Search the code for click handlers that navigate from something that is not a link.

Sleak already has this.

### 7. Make click targets big enough

Make every target at least twenty four pixels wide and high. This is the minimum in the Web Content Accessibility Guidelines. On touch screens use forty four to forty eight pixels. Leave about eight pixels between neighbors. You can grow the hit area with padding. Small targets cause missed taps.

How to check: Run a script that measures all clickable elements. Flag any under twenty four pixels, or under forty four on touch layouts.

Sleak already has this.

### 8. The whole card is the target

If a card has one destination, make the whole card the link. Give it one tab stop. Keep any second actions above the link layer. Clicking card padding that does nothing feels broken.

How to check: Click the padding of the card. It must navigate. Tab through the page. You must get one stop per destination.

Sleak already has this.

### 9. Do not nest clickable things

Never put a button inside a link. Never put a link inside a button. Do not show a pointer cursor on cards that only display things. Nested controls break keyboard use and screen readers.

How to check: Run a check that finds clickable elements inside links or buttons.

Sleak already has this.

### 10. Avoid disabled buttons

Keep buttons enabled and explain the problem when the person clicks. If a button must be disabled, say why right next to it. In forms, do not disable the submit button until the form is valid. Disable it only while the request is running. Disabled buttons have weak contrast, hide the reason, and screen readers often skip them.

How to check: List every disabled button and confirm each has a visible reason. Open an empty form. Submit must be enabled and must show errors on click.

Sleak already has this.

### 11. The default is the safe, common action

Make the common action the visual default. Never make a destructive action the default for the Enter key. Never give it the starting focus. This is the one home of this rule. Other principles point here. A dangerous default invites accidents.

How to check: Open each destructive dialog. Focus must start on Cancel, or nowhere.

Sleak has part of this.

### 12. Use one button order everywhere

Follow the platform order for confirm and cancel, and keep it the same across the whole app. Consistency matters more than which order you pick.

How to check: Compare the button order in every dialog.

Sleak does not have this yet.

### 13. Show every state of every control

Give each control its own look for enabled, hover, pressed, focus, loading and disabled. Do not change the font weight between states, because that shifts the layout. People need to see what the control is doing.

How to check: Take a screenshot of every state of every control variant.

Sleak already has this.

### 14. Act on release, so people can back out

Fire an action when the pointer is released, not when it goes down. Then people can slide away to cancel. This prevents accidental clicks. It is also required by the accessibility rules.

How to check: Search the code for actions tied to mouse down or pointer down.

Sleak does not have this yet.

### 15. Use a modal only when the interruption is worth it

A modal is a window that blocks the page until you deal with it. Use one for critical or irreversible warnings. Use one when you need input to finish something the person started. Use one for short wizard steps. Never use one for newsletters or ordinary form errors. Modals interrupt, and overuse trains people to dismiss them.

How to check: Justify each modal against this list.

Sleak already has this.

### 16. Use a side panel for parallel work

A nonmodal panel lets people keep working beside it. Use a drawer or side panel when people need the page at the same time. Do not let it cover the related content. This keeps people in context.

How to check: The main content stays usable while the panel is open.

Sleak does not have this yet.

### 17. Dialogs must handle focus correctly

Focus is the spot where the keyboard is acting. When a dialog opens, move focus inside it. Keep the Tab key inside the dialog. Close it with the Escape key. Return focus to the thing that opened it. Mark it as a dialog for screen readers, with a title. Stop the page behind it from scrolling. Without this, keyboard and screen reader users get lost.

How to check: Run all five checks by keyboard on each dialog.

Sleak has part of this.

### 18. Tooltips are only extras

A tooltip is the small text box that appears on hover. Never put essential information or errors only in a tooltip. Open tooltips on hover and on focus. Keep them open while the pointer is on them. Close them with Escape. Delay only the first tooltip in a group. Tooltips are easy to miss, and they fail for keyboard, touch and magnifier users.

How to check: Open each tooltip by keyboard, press Escape, then move the pointer onto it. It must stay until dismissed.

Sleak does not have this yet.

### 19. Choose the right way to disable

Use the built in disabled setting when the reason is obvious. Use the screen reader disabled mark when the control must stay reachable by keyboard, such as menu items, tabs and options. The choice decides whether keyboard users can find the control at all.

How to check: Tab through the disabled controls and compare them with this rule.

Sleak does not have this yet.

### 20. Switch or checkbox

Use a switch only for settings that apply right away. Use a checkbox when the change needs a Save or Submit. A switch promises an immediate effect.

How to check: Every switch saves without a separate button.

Sleak does not have this yet.

### 21. Tabs switch views, not actions

Use tabs only to move between related views of the same thing. Keep tab labels short. Show clearly which tab is selected. When tabs act like actions or steps, they break expectations.

How to check: No tab triggers a side effect or a save.

Sleak does not have this yet.

### 22. Stop double submits on the server

Do not rely only on disabling the button. Guard every request that changes data with a unique request key, or a server check. Button guards fail on slow networks and when scripts do not load.

How to check: Submit twice, very fast. Only one record must exist.

Sleak does not have this yet.

### 23. Prefer the native dialog element

Build modal dialogs on the browser's own dialog element, opened in its modal way. Then the rest of the page becomes inactive, Escape closes it, and it draws on top of everything. Hand built modals often leak focus to the background and break Escape.

How to check: Open each modal. Background elements cannot be focused or clicked. Escape closes it.

Sleak does not have this yet.

### 24. Choose the starting focus in a dialog

Put the starting focus on the thing people act on first. If there is none, focus the close button. If people only read and dismiss, focus the dialog itself. For destructive dialogs, the safe default rule wins. Landing on the first focusable element can put focus on a harmful or useless control.

How to check: Open each dialog by keyboard. Focus must land on the intended element.

Sleak does not have this yet.

### 25. Stacked dialogs close one at a time

When dialogs stack, Escape closes only the top one. Avoid stacking more than two. Closing everything at once loses the person's place and unsaved input.

How to check: Open a dialog from a dialog. Escape must close only the second one.

Sleak does not have this yet.

### 26. Inline editing has clear rules

Use inline edit for values that already exist and change often. Enter saves. Escape cancels. Keep visible Save and Cancel buttons. Make the read view and the edit view look the same. Never put inline edit inside a form. Saving only when focus leaves is not obvious, and mismatched styles leave people unsure what changed.

How to check: Edit each inline field by keyboard. Enter saves. Escape restores the old value. The buttons are visible.

Sleak does not have this yet.

### 27. Long inline text stays open

For inline edits with many lines, keep the editor open when focus leaves. Do not save or discard on that moment. A stray click must not commit or destroy half written text.

How to check: Type in a multi line inline field, then click elsewhere. The editor stays open with the text.

Sleak does not have this yet.

### 28. Hide it or disable it, by permission

Remove controls that a person can never use, for example when their role lacks the power. Show a disabled control only when it can become available. Then say why, and how to enable it. Always enforce every permission on the server. A dead disabled control looks broken. Hiding a reachable option kills discovery.

How to check: Every disabled control has a visible reason and a way to unlock it. No control is shown to a role that can never use it.

Sleak has part of this.

### 29. Copy buttons have a contract

Put copy buttons next to the value they copy. Label them with what they copy, for example "Copy branch name". Show a check mark and the word "Copied" for about two seconds. Show it only after the clipboard write really succeeds. Announce the result to screen readers. An early "Copied" is a lie when the write fails.

How to check: Block clipboard permission. No success state may show. A screen reader announces the result.

Sleak does not have this yet.

### 30. A failed copy has a fallback

When a copy fails, show an inline error on the button and announce it. Leave the value selectable so people can copy by hand. Remove the button where copying can never work. A silent failure leads people to paste old data.

How to check: Force the clipboard to reject. An inline error shows and the value is selectable.

Sleak does not have this yet.

## Part G. What the screen shows while loading, empty, broken or offline

This part is about every state a data screen can be in, besides the happy one. It covers loading, empty, errors, partial failure, offline and overflowing text.

### 1. Design five states for every data view

For every data screen and every data box, design loading, empty, error, overflow and loaded. Add partial and offline where they apply. Design loading first. Real data and real networks break screens that only fit the happy path.

How to check: Render each view with no response yet, with an empty list, with an error, with one item, with one thousand items, and with a three hundred character name.

Sleak has part of this.

### 2. Keep the page, swap only the data box

While loading, keep the sidebar, the title, the search and the labels in place. Swap only the box that holds the data. Never show a full page spinner. Do not gray out what the app already knows. People can orient themselves and start acting before the data arrives.

How to check: Slow the network down. Headings, navigation and the main action must show before the slow data.

Sleak has part of this.

### 3. Delay the loader, then hold it

Show a spinner or skeleton only after about three hundred to five hundred milliseconds. Once shown, keep it for at least two hundred to five hundred milliseconds. A loader that flashes for a blink looks like flicker. Experts disagree here. One source says delay a quarter second and hold half a second. Another says delay half a second and hold a fifth of a second. Pick one pair and store it as a shared setting.

How to check: Slow down a fast endpoint. No loader appears for fast answers. No loader shows for less than the hold time.

Sleak does not have this yet.

### 4. Pick the loader by how long the wait is

Under one second, show nothing. From about one to ten seconds, use a skeleton or a spinner for just that part. Over ten seconds, show what is happening, how far along it is, and a Cancel button. When the total is unknown, name the current item or the count. The wrong loader flickers or hides whether progress is happening.

How to check: Measure the slow end of each load time and match the loader type.

Sleak has part of this.

### 5. Never use only static loading text

Do not use plain, still text as the only sign of loading. Use a moving or progressing indicator. Never show a fake percent driven by a timer. Still text looks like a frozen app, and fake progress erodes trust.

How to check: Search for loading strings that have no moving sibling. No progress bar may be driven by a timer.

Sleak does not have this yet.

### 6. The skeleton matches the real layout

A skeleton is a gray placeholder shape shown while content loads. Build it from the real content. Use the same size, rows, columns and height. Never use a bare frame or a generic bar. Layout shift is when the page jumps because something loaded late. A mismatched skeleton causes that, and people click the wrong thing. A bare frame looks broken.

How to check: Compare the boxes of the skeleton and the loaded page. The layout shift score during loading must be near zero.

Sleak has part of this.

### 7. Skeleton for a page, spinner for a part

Use a skeleton for loading a whole page. Use a spinner or a card skeleton for one module. Each then matches the size of what is loading.

How to check: Page loaders are skeletons. Card loaders stay inside the card.

Sleak does not have this yet.

### 8. A refresh keeps the old data

When data refreshes, keep the old data on screen until the new data arrives. You may dim it, or show a small busy sign. Never drop back to a skeleton for data the person already had. Blanking known data feels like a step backward and loses the person's place.

How to check: Trigger a refetch. The previous data stays visible.

Sleak does not have this yet.

### 9. Show changes at once only when low risk

For low risk changes, such as a toggle, a check or marking done, show the result at once and save in the background. This is called an optimistic update. If saving fails, roll the change back and tell the person. Never do this for payments or deletes. It feels instant and stays honest.

How to check: Force a server error on each optimistic change. The screen must roll back and show a message.

Sleak does not have this yet.

### 10. Do not freeze the page during a save

Do not disable the whole page or the whole dialog to show loading. For a short wait, use a loader inside the button. For two to ten seconds, use a labeled overlay. Disabling everything drops the keyboard focus to the top of the page.

How to check: Use only the keyboard to submit a form. Focus must stay on the button.

Sleak does not have this yet.

### 11. Background tasks block little and stay

Show uploads, imports and syncs in a small widget people can collapse. Let people keep working. Keep the result visible until the person closes it. People often leave the page while the task runs.

How to check: Start a task, leave the page, and come back. The result is still shown.

Sleak does not have this yet.

### 12. Never leave a blank box

Give every list, table, board and search an explicit empty state. Blank space reads as loading, broken, or nothing to see.

How to check: Load each view with zero data. A message and a next step must show.

Sleak already has this.

### 13. Not loaded is different from empty

Start data as nothing at all while loading. Use an empty list only when the server said there are zero items. On failure, never set an empty list. A false "No items" message during loading or after an error is a lie.

How to check: Slow the network, then block the server. No empty state text may show before a real, successful, empty answer.

Sleak does not have this yet.

### 14. Tell the empty reasons apart

Use different empty states for three cases. The first is first use. The second is no results from a search or filter. The third is all done, or all caught up. The fix differs in each case. In one you create something. In another you loosen the filter. In the last there is nothing to do.

How to check: Trigger each reason and compare the text and actions.

Sleak does not have this yet.

### 15. Build the first use empty state well

Use a headline of three or four words. Add one sentence on what goes here and how it gets here. Add one main button that does exactly that. Add at most one second action, such as Learn more. The first empty view is the first teaching moment.

How to check: Count the actions in each empty state. There are at most two, and only one is main.

Sleak has part of this.

### 16. No results shows what was searched

Show what the person searched or filtered for. Offer a one click button to clear the filters. Offer to widen the scope. People need to see why nothing matched and how to fix it.

How to check: Apply a filter that matches nothing. The query is shown and the Clear button works.

Sleak does not have this yet.

### 17. The all done state feels good

When everything is done, say so plainly. Let it feel like a small reward. A finished queue is a high point, not an error.

How to check: Clear the queue. The view must say it is complete.

Sleak does not have this yet.

### 18. Errors say what failed, and whose fault

Never show only "Something went wrong". Say in plain words what failed. Say whether the cause was the person, the app, or an outside service. People need to know it was not their fault, and what to do next.

How to check: Search for generic error strings. Each error state must name the failure.

Sleak already has this.

### 19. Every error has a way to try again

Give every load error a Try again button. You may use Refresh or Contact support instead. Never leave the failed area blank. A silent blank gives no way to recover.

How to check: Block each server call in the browser tools. Every failed area must show an action.

Sleak does not have this yet.

### 20. Show an error code with a copy button

When retrying may not help, show an error code and a button to copy it. Support can then find the exact failure.

How to check: Server errors show a reference code and a working copy button.

Sleak does not have this yet.

### 21. Break only the box that broke

When one request fails, such as one chart or one panel, show the error in that box only. Keep the siblings that loaded. One failure must not hide data that worked.

How to check: Block one endpoint. Only its box shows an error.

Sleak does not have this yet.

### 22. Count and mark partial failure

Say how much failed, for example "one of five". Give the failed item its own fix action, such as Reconnect. Put a lasting marker on that item, not only a toast. A toast goes away, but the problem stays.

How to check: Fail one of several connections. The count, the item action and a lasting marker must all show.

Sleak has part of this.

### 23. Every screen offers a next step

Give every dead end, error, empty state and success state a visible next step. Dead ends strand people.

How to check: Walk through each of those states. A visible action must exist.

Sleak already has this.

### 24. Never print undefined, null or not a number

Show missing optional values as a fallback icon, a fallback image, or the words "Not set". In totals, add only known values. Raw nulls look broken, and wrong totals mislead.

How to check: In tests, search the rendered text for "undefined", "null", "NaN" and "object Object".

Sleak does not have this yet.

### 25. Shorten big numbers only in tight spots

Show exact numbers by default. Use short forms, like one point two K, only in tight slots such as summary tiles, chart axes and badges. Always show the exact value in a tooltip or title. Never shorten numbers in tables, forms or exports. This rule wins over the typography rule on the same subject. Long numbers squeeze labels in tight slots, but full numbers are clear everywhere else.

How to check: Render nine hundred ninety nine, one thousand, and one million two hundred thirty four thousand. Search for the short number formatter. Each use must be in a tile, axis or badge, with the exact value in a title.

Sleak does not have this yet.

### 26. Long unbroken text wraps and clamps

Let long web addresses, domains, codes and usernames break onto new lines. Clamp them to two lines. One long token can otherwise push the layout out of its panel.

How to check: Render a one hundred twenty character string with no spaces in every text slot.

Sleak does not have this yet.

### 27. Make truncation work in flex layouts

When a child in a flex row should cut off with an ellipsis, give it a minimum width of zero. Flex items refuse to shrink by default. Then long names never push siblings out.

How to check: Test a long name. Siblings stay inside the panel, the ellipsis shows, and the full value is in a title or tooltip.

Sleak does not have this yet.

### 28. Offline shows the last good data

When live data is unavailable, show the last snapshot and label it with its time, for example "Data as of ten forty two". Do not blank the screen. Stale data without a label misleads. Blank data is useless.

How to check: Cut the network. The snapshot and the time must appear.

Sleak does not have this yet.

### 29. Retry quietly, then show a banner

When the connection drops, retry first, with growing waits between tries. Only then show a lasting banner such as "Offline, reconnecting". Clear the banner when the connection returns. People get no noise on short blips, and real outages are never hidden.

How to check: Drop and restore the network. The banner shows only after the retries fail.

Sleak does not have this yet.

### 30. Errors last as long as their cause

Keep app level errors in a banner under the header that cannot be dismissed until the problem is solved. Keep background task errors until the person closes them. Give error toasts no timeout. Short lived error messages get missed.

How to check: Every error type has a persistence rule, and passes it.

Sleak does not have this yet.

### 31. Zero is data, not empty

Show a measured zero as the number zero in metrics. In charts, show it as a zero value. Keep empty states for when no records exist. Show a missing measurement as a gap, never as zero. Mixing zero, missing and empty tells people the wrong story about their data.

How to check: Seed one metric with zero and one with no data. They must look different.

Sleak does not have this yet.

## Part H. Forms and input

This part is about forms. It covers labels, hints, validation, errors, dates, passwords, file uploads and multi step flows.

### 1. Put a visible label above every field

Give every input a visible label above it, tied to the field in the code. Never use the placeholder as the only label. Placeholders vanish when you type, and they look already filled in.

How to check: Each input has a linked label. Clear the placeholder. The purpose must still be visible.

Sleak already has this.

### 2. The label sits closest to its own field

Place each label closer to its own field than to any other field. Avoid right aligned labels. Closeness shows which label belongs to which field.

How to check: The gap between a label and its field is smaller than the gap between that field and the next label.

Sleak already has this.

### 3. One column, small groups

Lay forms out in one column. Group fields in sets of about four to six. Use more space between groups than inside them. Short sections feel shorter and scan along one path.

How to check: There is no run of more than six ungrouped fields.

Sleak has part of this.

### 4. Ask only what you need

Remove every field you do not strictly need. Move optional ones, like company, address line two or a promo code, behind a link. Field count drives effort and abandonment. One study found about eight checkout fields is achievable.

How to check: Each field has a written reason.

Sleak has part of this.

### 5. Use one full name field

Use one "Full name" field unless the data really needs parts. Allow any length and any script. Do not force a family name or a letter case. In one study, forty two percent of people typed the full name into "First name" when fields were split. Names also differ by culture.

How to check: Test one word names, hyphens, apostrophes, non Latin scripts, and names over one hundred characters.

Sleak does not have this yet.

### 6. Mark the exception

Mark optional fields with the word "optional". If your product uses asterisks for required fields instead, explain the asterisk in text. Use one convention everywhere. Most fields are required, so marking the exception is quieter.

How to check: There is one convention per product. If asterisks are used, a legend explains them.

Sleak already has this.

### 7. Show the format before the error

Tell people the expected format, with an example, in a short hint near the field. Use one sentence and no links. People should know what to enter before they get it wrong. Screen readers read the whole hint aloud.

How to check: Formatted fields have a hint of under about fifteen words, with no links.

Sleak has part of this.

### 8. Set the right type, keyboard and autofill

On every field, set the correct input type, the right keyboard hint, and the right autofill token. For numbers like codes, use the numeric keyboard hint, not the number type. Turn off spellcheck for emails, codes and usernames. Autofill and the right keyboard cut typing. The accessibility rules ask for this too.

How to check: Scan the inputs for autofill tokens on name, address, email, phone and card fields.

Sleak has part of this.

### 9. Field width hints the answer

Size each input to the expected length. A postcode field is narrow. An address field is wide. Width tells people what is expected.

How to check: Compare each input's width with the longest expected value.

Sleak already has this.

### 10. Never block paste or autofill

Allow paste and password managers in every field. That includes password confirmation and one time codes. Blocked paste forces people to retype, and it fails the accessibility rules on sign in.

How to check: Paste into every input. Autofill must work on login.

Sleak does not have this yet.

### 11. Do not swallow keystrokes

Accept any typed character and explain the rule instead. Avoid hard length limits that silently stop typing. State limits in the hint and show a counter. Silently rejected characters look like a broken keyboard.

How to check: Type disallowed characters. They appear, and an explanation shows.

Sleak does not have this yet.

### 12. Show a busy submit button

While submitting, keep the button's width and label. Show a spinner inside it. Keep focus on it. Ignore more clicks until the server answers. The status stays in context, and double submits stop.

How to check: Submit on a slow network. The width is unchanged, a spinner shows, focus stays, and a second click is ignored.

Sleak has part of this.

### 13. Enter and Control Enter

In a form with a single input, the Enter key submits. In a multi line text box, Enter adds a new line, and Control or Command plus Enter submits. This matches what people expect from the keyboard.

How to check: Test each form type with the keyboard.

Sleak already has this.

### 14. Warn before losing unsaved work

Warn people before they leave when typed data would be lost. Or save it as a draft. Losing typed work is costly.

How to check: Edit a field, then click a navigation link. A warning or a saved draft must result.

Sleak does not have this yet.

### 15. Autosave drafts and survive timeouts

Autosave long forms as drafts. Restore entered data after a session expires or the app crashes. Lost work is a major barrier for people with cognitive disabilities.

How to check: Let the session expire in the middle of a form, then sign in again. The data must come back.

Sleak does not have this yet.

### 16. Use smart defaults, ask nothing twice

Pre fill likely values. Never ask for the same information twice in one journey. Offer "same as shipping" where it fits. Defaults prevent slips. Asking twice fails the accessibility rules on redundant entry.

How to check: Map the journey. Each fact is entered once.

Sleak does not have this yet.

### 17. Delay account creation

Let people finish the main task first. Offer an account at the end, where only a password needs adding. Forced sign up before any value causes people to quit.

How to check: The main flow can be completed as a guest.

Sleak does not have this yet.

### 18. Validate late, clear early

Do not flag a field on focus or while typing. Check formatted fields when the person leaves the field. Check empty required fields on submit. Once a field shows an error, re check on every keystroke and clear the error the moment it is fixed. Early errors punish normal behavior, and stale errors mislead. Experts disagree on timing. The government design system says wait for submit. Other research groups say check when the person leaves the field. This merged default takes a middle path.

How to check: Tab through an empty form. No errors show. Fix an error. It clears before the person leaves the field.

Sleak has part of this.

### 19. Flag impossible input at once

Show an error immediately only when the input can never become valid. An example is letters in a digits only field. Check fixed length fields once they reach full length. Early flags save effort, without false alarms.

How to check: List the fields checked early. Each has a rule that can never become valid.

Sleak does not have this yet.

### 20. Recheck dependent fields

When a field changes, check again the fields that depend on it, such as a confirm email or a date range. Check dates as a whole. A leftover "does not match" error is misleading.

How to check: Fix the first email after a mismatch. The confirm field updates.

Sleak does not have this yet.

### 21. Show success cues only for hard fields

Show success cues only where the rule is not obvious. Examples are a check mark, a strength meter, or "username available". The cues reassure without clutter.

How to check: Success cues appear only on complex fields.

Sleak already has this.

### 22. The server is the source of truth

Always validate on the server. Keep the error path at submit time, even when checks run inline. Checks in the browser can be bypassed, or may fail to load.

How to check: Turn off scripts and submit bad data. Errors must still show.

Sleak does not have this yet.

### 23. Show a summary and inline errors, and move focus

When a submit fails, show an error summary at the top with links to the fields. Also show a message at each field. Move focus to the summary. Start the page title with the word "Error". People get an overview and a location, and screen readers announce it at once.

How to check: Submit bad data. Focus lands on the summary, and the title starts with "Error".

Sleak has part of this.

### 24. Same words inline and in the summary

Use identical text for a field's inline error and its entry in the summary. Reuse the key noun from the field label. Different wording looks like two separate problems.

How to check: Compare the summary strings with the inline strings.

Sleak does not have this yet.

### 25. Keep everything the person typed

When a save fails, keep every value, valid or not. Show the error at the top. Make retry one click. Retyping is the worst recovery cost.

How to check: Force an error on a long form. All values remain.

Sleak already has this.

### 26. Errors are never color only

Mark errors with red, an icon, a text message and a border. Add a visually hidden "Error" prefix for screen readers. Do not animate the text. Color blind and screen reader users need more than a hue.

How to check: A grayscale screenshot still shows the errors. A screen reader reads "Error".

Sleak already has this.

### 27. Errors are not tooltips or modals

Show field errors as lasting text under the field. Never show them only in a tooltip. Never show them in a modal. Tooltips get missed, and modals disrupt.

How to check: No validation error shows in a tooltip or a dialog.

Sleak has part of this.

### 28. Use errors only for fixable problems

Use error messages only for problems the person can fix. For eligibility, permission or capacity, send people to a page that explains the situation. A field error cannot fix a person who is not eligible.

How to check: No eligibility rule appears as a field error.

Sleak does not have this yet.

### 29. Be forgiving about formats

Accept spaces, dashes, brackets, any letter case, a typed currency symbol, and trailing spaces. Then clean the value up yourself. Never force one rigid pattern. This is often called being liberal in what you accept. Strict formats punish pasting, dictation and natural typing.

How to check: Enter phone, date and card numbers in three to five formats each. All must be accepted.

Sleak does not have this yet.

### 30. Give a way past a wrong validator

Let people override a validator they are sure is wrong, for example for an unusual address. Or offer an explicit Validate step for complex fields. Validators are sometimes wrong.

How to check: Each strict validator has an override or another path.

Sleak does not have this yet.

### 31. Constraints prevent slips

Make impossible input impossible. For example, allow no return date before departure, and no past dates for scheduling. Offer presets for common values. Constraints beat error messages.

How to check: Try an invalid combination. The screen must not allow it.

Sleak does not have this yet.

### 32. Catch likely mistakes before submit

Warn about probable mistakes before submit. For example, the text says "attached" but nothing is attached. Offer "Did you mean" for known values. Prevention is cheaper than recovery.

How to check: Each of the top support complaints has a pre submit check where possible.

Sleak does not have this yet.

### 33. No surprise change on input

Changing a select, a radio button or a checkbox must not submit the form, navigate, open a window, or move focus. The exception is when people were told first. Unexpected changes disorient people.

How to check: Change each control. Nothing may submit or navigate.

Sleak does not have this yet.

### 34. Pick the right control for the choice

Use radio buttons for one choice from a few. Use checkboxes for many choices. Use a select or autocomplete for long lists. Use a stepper for small numbers. Stack options vertically. The shape of the control tells people how many they can pick.

How to check: Selects with fewer than about five options should become radio buttons.

Sleak already has this.

### 35. Start with one question per page

In long transactional flows, start with one question per page. Add a back link, a specific heading and a Continue button. Keep the browser Back button working. Simple pages are easier to complete and to announce.

How to check: Press Back at each step. The earlier state must show.

Sleak has part of this.

### 36. Use wizards only for independent steps

Split a flow into steps only when the steps do not depend on each other. Keep things used together on one screen. Dependent steps force people back and forth.

How to check: No step needs an edit to an earlier step before it can continue.

Sleak does not have this yet.

### 37. Show honest progress

Show "Step X of Y" only when Y is reliable. Test without an indicator first. A wrong total misleads.

How to check: The step total is fixed, or recalculated honestly.

Sleak has part of this.

### 38. Let people check their answers before commit

Before the final submit, show a review page. Group the answers. Give each item a Change link that returns to the review page. Use a button that names the action. People catch mistakes before they commit.

How to check: Edit from the review page. The person returns to the review page, not to step one.

Sleak does not have this yet.

### 39. Use a task list for multi session forms

For long forms done over several sessions, use a task list. Start task names with a verb. Allow any order. Use few statuses. Use "Cannot start yet" for blocked tasks. People come back over several sessions.

How to check: Statuses are limited to Completed and Incomplete, unless research says otherwise.

Sleak does not have this yet.

### 40. Make a full confirmation page

End a transaction with a reference number. Say what happens next and when. Add contact details, links to next steps, and a way to keep a record. People need proof and clarity after they commit.

How to check: Tick off every item on the confirmation screen.

Sleak has part of this.

### 41. Make sign in accessible

Do not require memory, retyping or puzzles to sign in. Allow paste, password managers, passkeys or a magic link. Give CAPTCHA an alternative. Cognitive tests block people.

How to check: Paste into the password and code fields. Password managers must fill the form.

Sleak does not have this yet.

### 42. Do not over style inputs

Keep inputs recognizable as inputs. Give them a border with a contrast ratio of at least three to one. Stylized inputs are missed.

How to check: Measure the input border contrast.

Sleak already has this.

### 43. Ask for known dates by typing

For known dates, such as birth or issue dates, use typed day, month and year fields. Accept month names and short names. Give an example with a day over twelve and a month under ten, such as "27 3 2007". Typing is fastest for known dates. Accepting month names cut errors sharply in government research.

How to check: Enter "jan" and "1" as the month. Both must be accepted. The hint example follows the day and month rule.

Sleak does not have this yet.

### 44. Use calendar pickers only where they help

Use a calendar only for near future or recent dates, or when the weekday matters. Never make it the only input. Allow relative entries like "tomorrow". Calendars are slow for distant dates, and they block people who type.

How to check: Every date picker also accepts typed input.

Sleak does not have this yet.

### 45. Show date errors in priority order

Show only the highest priority date error. The order is missing first, then impossible, then a rule such as "must be in the past". Highlight only the field at fault. Several date errors at once confuse people about what to fix first.

How to check: Enter an incomplete and impossible date. One message shows, about the missing part.

Sleak does not have this yet.

### 46. Password fields follow a contract

Hide passwords by default, with a Show toggle. Set the autofill hint to new password or current password. Always allow paste. Never use a length limit on password fields. Password managers and pasting must work. Silent cutting creates passwords people cannot reproduce.

How to check: Scan password inputs for the autofill value and for no length limit. Paste must work.

Sleak does not have this yet.

### 47. Ask for a file only when it is critical

Ask for a file only when the service really needs it. Let people reuse a file already uploaded in the same journey. State the accepted types, the size limit and the count limit before people choose. Uploading is hard on phones and public devices. Limits learned after the fact waste effort.

How to check: Each upload field shows types, size and count limits in its hint.

Sleak does not have this yet.

### 48. Give uploads a visible drop zone and a button

Offer a visible, always present drop zone together with a Choose file button. Keep it usable by speech input users. Upload by dragging only excludes keyboard, touch and speech users.

How to check: Upload a file by button, by dragging, and by keyboard.

Sleak does not have this yet.

### 49. One message for each upload failure

Give each upload failure its own message. The cases are none selected, wrong type, too big, empty, virus found, password protected, upload failed so try again, and too many files. A generic "upload failed" gives no route to fix the file.

How to check: Trigger each failure. Each shows its own message that names the limit.

Sleak does not have this yet.
## Part I. Getting around the product

This part is about how people find their way. It covers menus, labels, the back button, help, and knowing which account you act in.

### 1. Do not hide the main menu on a big screen
On a desktop screen, show the main menu items in plain sight. On a phone, show up to four main items as links or a tab bar. Hidden menus make people find less and work slower. Studies found tasks took at least 39 percent longer.
How to check: On a wide screen, look for a three line menu button. There must be none.
Sleak does not have this yet.

### 2. Show where the person is
Mark the current place in the menu. Do not use color alone. Add a second cue, such as a bold label or an icon. Name each menu item the same as the title of the page it opens. People then always know where they are.
How to check: Open every page. Exactly one menu item is marked, and its name matches the page heading.
Sleak has part of this.

### 3. Add a breadcrumb trail on deep pages
A breadcrumb trail is a row of links that shows the path to the current page. On deep sites, put it under the main menu. End it with the current page, without a link. Make it shorter on phones. Skip it on shallow sites. It helps people who land deep in the product to climb back up.
How to check: Click every crumb except the last one. Each opens a real page.
Sleak does not have this yet.

### 4. Keep the view state in the address
Keep filters, tabs, sorting, page numbers and open panels in the page address. Then a refresh, a shared link and the back button all bring the same view back.
How to check: Set each state. Reload the page. Open the copied address in a new tab. The view must be the same.
Sleak does not have this yet.

### 5. Back must restore the earlier state
Keep the back button working after a pop-up or a step inside the page. Restore the scroll position, the selection and what the person typed. A broken back button breaks the picture people have in their head of how the product works.
How to check: Open a pop-up and press back. Open an item deep in a list and press back. The place must be kept.
Sleak already has this.

### 6. Give each page a title, one heading and a skip link
Change the page title on every route. Give each page one clear heading that says its purpose. Add a link at the very start that skips to the main content. This helps with browser tabs, history, and screen readers.
How to check: Move between pages and watch the title change. Count the main headings. Press the Tab key once on a new page. A skip link must show.
Sleak has part of this.

### 7. Labels must hint at what is behind them
Write menu and link labels so they predict the content. Use the words your users use, not your internal names. People follow the label that smells most like their goal.
How to check: Run a tree test. A tree test shows people only the menu words and asks where they would click. At least 80 percent should pick the right place.
Sleak does not have this yet.

### 8. Test the structure before you draw screens
Build the structure from card sorting. Card sorting means people group topics into piles. Then check the structure with a tree test before you draw any screen. A wrong structure is expensive to fix once the screens exist.
How to check: A tree test report exists for the main menu.
Sleak does not have this yet.

### 9. Put the key items at the ends
Put the most important menu items first and last. Put the less important ones in the middle. People remember the first and last items best. This effect has a name, serial position.
How to check: Look at each menu. The key items sit at the two ends.
Sleak does not have this yet.

### 10. One route to each side option
Give each advanced option one clear way to reach it. If you add more ways, label them all the same. Extra routes add clutter and doubt.
How to check: Pick each advanced option. Confirm one main path reaches it.
Sleak does not have this yet.

### 11. Keep help in the same place
Put help in the same spot on every page. Help means contact, chat, or common questions. Make it reachable from every step of a task. People who struggle must find help fast. The Web Content Accessibility Guidelines ask for this. After this, call them the accessibility rules.
How to check: Compare the help link position on every page type.
Sleak does not have this yet.

### 12. Do not send people away to finish a task
Do not make people leave the flow to find information. People see one window at a time. Copying between apps adds mistakes.
How to check: Walk through each task. No step needs data from another app or page.
Sleak does not have this yet.

### 13. Always show the active account
Show the active account, channel, or workspace in the frame of the app at all times. Show it again on any page that changes shared settings. If the person has only one, hide the switch control. Acting in the wrong account is a serious mistake, and it is silent.
How to check: Open every route. The workspace name shows in the frame. On settings pages, it also shows next to the title.
Sleak does not have this yet. One source page was blocked when we checked it, so verify it before this goes into Sleak.

### 14. Dangerous actions name the account
When an action deletes something or sends something outward, name the target account or channel in the confirmation. For example, say delete three commands from channel X. People who manage several accounts click through on autopilot, unless the target is in the words.
How to check: Read the confirmation text for delete, publish and send. Each names the workspace.
Sleak does not have this yet.

## Part J. Search, filters, tables and data

This part is about finding things and working with lists of data. It covers search boxes, filters, tables, bulk actions, and long lists.

### 1. Make search visible and simple
Where search matters, put a visible search box in the same place on every page. Make it wide enough for a normal query, about 27 characters. People look for a box, not an icon.
How to check: Search shows on every route of a content heavy product.
Sleak does not have this yet.

### 2. Search everything by default
Make the default search cover the whole product. On the results page, say what the scope is. Offer one click to widen it. People overlook scope menus.
How to check: A narrowed result shows its scope and a Search everywhere action.
Sleak does not have this yet.

### 3. Set limits and keys for suggestions
Show up to about 10 suggestions on desktop. Show from 4 to 8 on a phone. Bold the part that the system predicted. Support the arrow keys, with looping, and the Enter key. Avoid a scrollbar inside the list. Most people pick from the first few.
How to check: Move through the suggestions with the keyboard. Count the items shown.
Sleak does not have this yet.

### 4. Use clear filter categories
Use specific filter groups that do not overlap. Put general ones first. Put values in a logical order, numbers by size and names from A to Z. Cover the filters people really need. Vague or missing filters drive people away.
How to check: Compare the filter groups with the real search logs.
Sleak does not have this yet.

### 5. Filters apply to the whole set
Apply filters and sorting to all results, not only the current page. Then go back to page one. A filter that works on one page only misleads people.
How to check: Filter while on page three. The result starts at page one of the filtered set.
Sleak does not have this yet.

### 6. Show applied filters and let people remove them
Show each active filter as a small chip that people can remove. Add a Clear all action. Show the number of results. Hidden filters make data look like it is missing.
How to check: With filters on, chips and a count show above the results.
Sleak does not have this yet.

### 7. Keep table headers and the first column in view
In a table taller than the screen, keep the column headers fixed at the top. In a table that scrolls sideways, keep the first column fixed. People lose track when headers scroll away.
How to check: Scroll a long table and a wide table. The headers stay.
Sleak does not have this yet.

### 8. Let people choose their columns
Let people show and hide columns. Let them compare items side by side in one view. Comparing from memory is hard.
How to check: Wide tables have a column picker.
Sleak does not have this yet.

### 9. Signal hidden columns
When more columns exist off screen, show a cut off column or a shadow at the edge. Keep sideways scrolling to a minimum. People miss what they cannot see.
How to check: At a narrow width, a cue shows that more columns exist.
Sleak does not have this yet.

### 10. Align number columns to the right
Align number columns and their headings to the right. Use digits of equal width. Put the units in the heading. Then digits line up by place value, and people compare numbers fast.
How to check: Number cells are right aligned and use equal width digits.
Sleak does not have this yet.

### 11. Show and announce the sort order
Show which column is sorted and in which direction, with an icon. Also give that information to screen readers. Make the sortable headers work with the keyboard. People and screen readers need to know the order.
How to check: The sorted header shows a direction icon and tells screen readers its sort state.
Sleak does not have this yet.

### 12. Use real table structure
Build data tables with real table markup. Mark the header cells so screen readers know their scope. Keep the thin row lines inside the component. Screen readers move through tables by their headers.
How to check: Each data table has proper header cells.
Sleak already has this.

### 13. Make bulk actions explicit
When rows are selected, show how many, and show a bar of batch actions. Say whether select all means this page or all results. Offer undo for bulk changes. A bulk action multiplies the cost of a mistake.
How to check: Select all and read the bar. It states the scope and the count.
Sleak does not have this yet.

### 14. Offer density modes
For data heavy views, offer compact rows and comfortable rows. Build both from the same spacing tokens. Remember the choice. Experts want density. New users want air.
How to check: Switch the density setting. Row height changes through tokens only.
Sleak does not have this yet.

### 15. Virtualize long lists
Virtualizing means drawing only the rows that are on screen. Do this for lists of more than a few hundred rows. Drawing thousands of rows is slow.
How to check: Test a list of 10,000 rows. Scrolling must stay smooth, with each frame under 16 milliseconds.
Sleak does not have this yet.

### 16. Pick the paging style by the task
Use endless scrolling only for casual browsing with no goal. When people find, compare, or come back to items, use page numbers or a Load more button. Endless scrolling hides the footer, loses the place, and fails for keyboard users.
How to check: Each list records its paging style and the user goal.
Sleak does not have this yet.

### 17. Get the page number details right
Hide the pager when there is only one page. Show page X of Y in the title. Use dots to show gaps. Send an invalid page number to page one. A pager must help, not add cost.
How to check: A list with one page shows no pager.
Sleak does not have this yet.

### 18. Load more shows counts and keeps the place
Show a line such as Showing 40 of 312 next to Load more. Keep the scroll position when the person goes back. People need to know how much is left, and they must not lose their place.
How to check: Load more twice. Open an item. Press back. The position and the count are kept.
Sleak does not have this yet.

### 19. Give select all three states
The select all box in the header has three states. It can be empty, checked, or half filled when only some rows are selected. People must see that a partial selection exists.
How to check: Select one row. The header box shows the half state, and screen readers hear mixed.
Sleak does not have this yet.

### 20. Batch mode replaces row actions
When rows are selected, show the batch bar at the top of the table. Turn off the action menus on each row. Leave batch mode when the person cancels or deselects all rows. Otherwise it is unclear whether an action hits one row or all selected rows.
How to check: Select two rows. Row menus are off. Deselect all. The bar goes away.
Sleak does not have this yet.

### 21. Row actions are inline under three, else in a menu
When a row has fewer than three actions, show them as icon buttons in the row. With three or more, put them in one overflow menu per row. Few actions should be visible. Many actions crowd every row.
How to check: Count the actions for each row type. Fewer than three are inline. Three or more are in a menu.
Sleak does not have this yet.

### 22. The table toolbar holds table wide actions only
Use the toolbar above the table for actions that affect the whole table. Examples are settings, complex filters, and export. Use at most five, and put the rest in an overflow menu. Match the toolbar height to the row height. Mixing row actions and table actions in one bar blurs the scope.
How to check: The toolbar has five or fewer actions. None act on a single row.
Sleak does not have this yet.

### 23. Support keyboard multi select
In lists and grids where many items can be selected, support these keys. Shift plus an arrow extends the selection. Shift plus space selects a range from the last selected item. Control or Command plus A selects all. Pick one selection model for the whole product. Range selection by keyboard is expected. It is the only fast way for keyboard users.
How to check: In each multi select list, do a range select and a select all with the keyboard only.
Sleak does not have this yet.

## Part K. Feedback, notices, recovery and live data

This part is about how the product talks back. It covers confirmations, errors, undo, notifications, and screens that update by themselves.

### 1. Acknowledge every action
Give every action a visible response that fits its weight. Small actions get a change of state. Long actions get a progress cue. Show the change on the object itself. Without feedback, people repeat actions or think it failed.
How to check: Click every control on a slow network. Each one shows a change within a tenth of a second.
Sleak has part of this.

### 2. Know the response time limits
A tenth of a second feels instant. Past one second, show a busy cue. Past ten seconds, show percent done and a Cancel button. Give the first feedback within 400 milliseconds. This last rule is called the Doherty threshold. These limits come from human perception.
How to check: Measure the time from input to first feedback for each action. Use the value that three out of four people get or better.
Sleak has part of this.

### 3. Show feedback where the eye is
Put the status cue where the person just acted. For example, put it inside the button, or in the region that loads. Do not put it in a far corner. Eye tracking shows that people miss distant cues.
How to check: Each feedback message appears inside the control or region that caused it.
Sleak does not have this yet.

### 4. Never change state silently
When an outside event changes something the person cares about, tell them and let them decide. Examples are an item that sold out, a price change, or a session that is about to end. Silent changes break trust and control.
How to check: List the changes that the server causes. Each has a visible explanation.
Sleak does not have this yet.

### 5. Status messages must reach screen readers
Announce status messages, such as saved, result counts and progress, to screen readers without moving focus. Use the polite kind of announcement for these. Use the urgent kind only for errors. Do not use the urgent kind for routine updates. Without this, screen reader users are blind to the status. The accessibility rules require it.
How to check: With a screen reader on, run each async action. Each message is announced once.
Sleak has part of this.

### 6. Pick the message type by cause
Use a validation message for a problem with what the person entered. Use an indicator for the state of one element. Use a notification for a system event. Pick banner, section message, inline message, toast, or modal by how severe it is. Each type has its own lifetime, place and urgency.
How to check: Each message maps to one type and one component.
Sleak has part of this.

### 7. Toasts are passive
A toast is a small message that appears and fades away. Use toasts only for passive confirmations. Keep them short and closable. Show them for about 5 to 8 seconds, and longer for screen readers. Allow at most an Undo action, and never a promotion. Pause the timer while the pointer or focus is on the toast. Make any action in a toast also reachable in a lasting place, such as history, a row menu, or a banner. One platform measured only 0.8 percent clicks on toast buttons. A vanishing toast is also a time limit under the accessibility rules, so slow readers could lose their only way to undo.
How to check: No toast carries a required action or a critical error. Hover on a toast and it stays. After it closes, the action is still available elsewhere.
Sleak has part of this.

### 8. One banner per page
Show at most one banner on a page. Put it before the main heading. Never use it for form errors. Never show it together with an error summary. Overused banners become invisible.
How to check: Count the banners in each view.
Sleak does not have this yet.

### 9. Autosave status lives in the layout
After the first autosave, confirm once. Then show a lasting save state in the header, such as Saved two minutes ago. Do not autosave changes that go live unless the person presses Publish. Repeated toasts are noise, and live changes need intent.
How to check: Autosave pages show a save state in the header.
Sleak does not have this yet.

### 10. Prefer undo over confirm
Offer undo or soft delete for destructive actions. Soft delete means the item is hidden first and removed later. Ask for confirmation only when undo is impossible. People click through confirmations on autopilot. Undo removes the worry.
How to check: Each delete has undo, soft delete, or a good reason for a confirmation.
Sleak already has this.

### 11. Make confirmations specific
Name the item and the result in the confirmation. Label the buttons with outcomes, such as Delete file and Keep file. A plain Are you sure with Yes and No gives people nothing to check. The default focus follows the rule on dialogs in the components part.
How to check: The dialog text contains the item name. The buttons are not Yes, No, or OK.
Sleak already has this.

### 12. Friction grows with danger
Confirm only serious or irreversible actions. Use type to confirm only for the rarest worst cases. Show red only at the point of no return. Heavy friction used often becomes automatic and stops protecting people.
How to check: List all confirmations. Type to confirm exists only on the rarest destructive actions.
Sleak already has this.

### 13. Make money and data changes safe
Every submission that commits money, a legal agreement, or a change or deletion of user data must be reversible, checked, or confirmed. At least one is required by the accessibility rules.
How to check: Tag each such flow with which of the three it meets.
Sleak has part of this.

### 14. Give an emergency exit everywhere
Give every flow, modal and state a clearly labeled Cancel, Close, or Back. People act by mistake and need a quick way out.
How to check: Each modal and each wizard step has a visible exit.
Sleak already has this.

### 15. Close the loop
End every multi step task with a clear completion state. Closure tells people they can move on.
How to check: Each flow ends on a success screen or message.
Sleak has part of this.

### 16. Delay only to build trust
Add an artificial delay only when it makes a weighty result feel trustworthy, such as a security scan. Never use it to hide slowness. Keep it short. An instant result on a weighty task can feel fake.
How to check: Each deliberate delay has a written purpose.
Sleak does not have this yet.

### 17. Show how fresh the data is
On live data, show the last update time, the sync status, and a manual refresh. Use the plain labels Live, Stale, and Paused. People assume numbers are current.
How to check: Cut the live connection. The screen shows Stale within seconds.
Sleak does not have this yet.

### 18. Pace live updates and let people pause
Refresh each number at the speed it really changes. Stagger the updates. Offer a pause or a snapshot on every area that updates by itself. Constant motion strains people and blocks reading. The accessibility rules ask for a pause control.
How to check: Each live panel has a pause control. No panel repaints all at once.
Sleak does not have this yet.

### 19. Do not move what the person is about to click
Never reorder rows or insert rows under the pointer or under the reading position. Queue the updates, and show a note such as 3 new items. Jumping lists cause wrong clicks and a lost place.
How to check: Insert rows while the pointer is on a row. The target does not move.
Sleak does not have this yet.

### 20. Alerts explain themselves
Give each alert its trigger, the reason it fired, whether action is needed, and a cue that is not color alone. Unexplained alerts get ignored.
How to check: Each alert shows a reason, a severity icon or word, and an action.
Sleak does not have this yet.

### 21. Change one thing at a time
Avoid several competing changes at once. Give a clear cue for a major change. This matters because of change blindness. When attention is limited, people do not see changes.
How to check: Trigger an update. One region changes, and it has a cue.
Sleak does not have this yet.

### 22. Show restraint with notifications
Send notifications only for things people care about. Let them choose the channels and how often. Batch the low priority items. Too many notifications make people turn everything off.
How to check: A notification settings page exists with controls for each type.
Sleak has part of this.

### 23. Keep people in control
Do not submit, advance, or move content without an action from the person. Surprise changes make people feel they cannot get the result they want.
How to check: No content moves or submits without input.
Sleak does not have this yet.

### 24. Never overwrite a parallel edit in silence
Send each save as a conditional request that carries the version the person loaded. When the server reports a conflict, show what changed. Let the person merge, reload, or overwrite on purpose. Otherwise the last save silently destroys another person's work. This is called the lost update problem.
How to check: Edit the same record in two tabs and save both. The second save shows a conflict. It does not overwrite silently.
Sleak does not have this yet.

### 25. Show who else is here
When several people can edit the same object, show who is present as a stack of avatars in the object header. Mark the field that each person is editing. Collapse the stack into a list when it gets crowded. People avoid overlapping edits only if they can see them.
How to check: Open the same item as two users. Each sees the other in the header and next to the field being edited.
Sleak does not have this yet.

### 26. Be honest about urgency
Give each type of notification one fixed urgency level that matches its real impact. The levels are passive, active, time sensitive, and critical. Use time sensitive only for events that happen now or within the hour. Overstated urgency teaches people to ignore or switch off notifications.
How to check: A registry lists each notification type with its level and the reason. No marketing or digest item is time sensitive.
Sleak does not have this yet.

### 27. No promotional notices without opt in
Send marketing or promotional notifications only after the person clearly opts in. Give a settings screen in the app where they can change the choice at any time. Unrequested promotion is the fastest way to get the whole channel muted.
How to check: Promotional types are off by default. The settings screen has a switch for each type.
Sleak does not have this yet.

## Part L. Motion

This part is about animation. It says when to animate, how long, how to make it smooth, and how to keep it safe for people who are sensitive to motion.

### 1. Motion needs a purpose
Ship an animation only if it shows where something is, gives feedback, or shows continuity. Write that purpose in its spec. Decorative motion costs attention.
How to check: Each animation has a spec row that names its purpose.
Sleak already has this.

### 2. Match motion to how often people see it
If people see an action over 100 times a day, give it no animation. For actions seen tens of times a day, use a fade of 100 to 150 milliseconds. For occasional actions, use 150 to 250 milliseconds. For rare moments, you may spend a delight budget. Repeated long motion becomes friction.
How to check: Motion on hot paths, such as rows, hover and toggles, is 150 milliseconds or less.
Sleak already has this.

### 3. Keep durations in range
Keep interface motion between 100 and 300 milliseconds. A press is from 100 to 160. A tooltip is from 125 to 200. A dropdown is from 150 to 250. A modal is from 200 to 300. Half a second is the hard ceiling. The shortest time that is not jarring wins.
How to check: Search the code for durations. None is above half a second without a written reason.
Sleak already has this.

### 4. Use named duration and easing tokens
Take durations and easing curves from a shared scale of named tokens. For example, use steps of 50 milliseconds from 50 to 400, plus named curves. Never use raw values. A shared scale keeps motion consistent.
How to check: Components contain no raw millisecond values and no raw curve values.
Sleak has part of this.

### 5. Exit faster than enter
Make things leave faster than they arrive. For example, 300 milliseconds in and 200 milliseconds out. An exit should get out of the way.
How to check: In each token pair, the exit is shorter than the enter.
Sleak does not have this yet.

### 6. Duration grows with distance
Use longer durations for larger surfaces and longer travel. Use shorter ones on desktop, about 150 to 200 milliseconds, than on mobile, about 300 milliseconds. Large travel needs more time to feel natural. Pointer users expect speed.
How to check: Large surface tokens are longer than small control tokens. Tokens are set for each device type.
Sleak does not have this yet.

### 7. Choose easing by direction
Use ease out for things that enter and for feedback. Use ease in and out for movement across the screen. Never use a linear curve for position. Fast then settle feels responsive. Experts disagree here. Some design guides use ease in for exits. Sleak forbids ease in on interface motion. This conflict must be settled in Sleak.
How to check: Easing tokens exist for each direction. Hover and press use ease out.
Sleak has part of this.

### 8. Animate only transform and opacity
Animate only position changes made with transforms, and opacity. Never animate top, left, width, height, or shadow. Never use a catch all transition. The browser handles those two cheap properties well. They also do not cause layout shift. Layout shift means the page jumps when something changes size.
How to check: Search the transitions and keyframes for layout properties. There should be none.
Sleak already has this.

### 9. Never scale up from zero
Enter from a scale of 95 to 97 percent plus a fade. For popovers, set the origin of the motion at the trigger. Growing from zero looks cartoonish and feels disconnected from the trigger.
How to check: Search the code for a scale of zero. There should be none.
Sleak already has this.

### 10. Watch mass fading
Avoid fading many elements at the same moment. Mass opacity changes are expensive to draw.
How to check: Profile pages that fade many nodes together.
Sleak does not have this yet.

### 11. Drive animation by time, not by frames
Compute animation progress from elapsed time, not from a frame count. Frame based speed changes with the hardware.
How to check: Script based animations use the time value that the browser passes to each frame.
Sleak does not have this yet.

### 12. Use arcs for long moves
Move things along curved paths on large diagonal moves. Natural objects move in arcs.
How to check: Review the animations that travel far.
Sleak does not have this yet.

### 13. Delay hover previews, not hover feedback
Delay hover previews and hover cards a little. Keep the hover feedback of a button instant. Instant previews flood the screen when the pointer crosses it.
How to check: Hover cards have a delay. Buttons have none.
Sleak does not have this yet.

### 14. Respect reduced motion
Many people set their system to reduce motion. When that setting is on, replace scale, slide, zoom and parallax with a fade or nothing. Also offer a motion setting inside the app. Motion can cause dizziness and nausea for people with vestibular problems. The accessibility rules list this only at the highest level, but Sleak requires it as a higher bar than the normal floor.
How to check: Turn on the reduce motion emulation. No transforms or parallax remain, except essential ones.
Sleak already has this.

### 15. No parallax and no scroll hijacking
Parallax means layers move at different speeds when you scroll. Do not ship parallax or effects tied to scrolling, unless reduced motion turns them off. Never take over the scroll speed. These effects cause discomfort and take away control.
How to check: Effects tied to scrolling are switched off by the reduced motion setting.
Sleak does not have this yet.

### 16. Flash no more than three times a second
Never flash content more than three times in any second. Flashing can trigger seizures.
How to check: Run a flash analyzer on animations and video.
Sleak does not have this yet.

### 17. Let people pause anything that moves alone
Give a pause, stop, or hide control to any motion that starts by itself and lasts over five seconds. Examples are carousels, tickers, and loops. Moving content distracts and blocks reading.
How to check: Every carousel and loop has a visible pause control.
Sleak does not have this yet.

### 18. Animate live values gently
When a live value changes, animate it for 200 to 400 milliseconds with a soft pulse. Animate chart changes for 300 to 600 milliseconds. Keep plain feedback at 100 to 150 milliseconds. Subtle motion marks a change without distraction.
How to check: Live update animations fall in these ranges and respect reduced motion.
Sleak does not have this yet.

### 19. Motion is never the only feedback
Pair every animated signal with a still cue, such as text, an icon, or a state. People who use reduced motion or a screen reader miss motion.
How to check: Turn off animations. Every state change is still visible.
Sleak already has this.

### 20. Springs and staggers are scarce
Use at most one spring or expressive hover in each view. Keep the bounce between zero and 0.3. Use a stagger, where items appear one after another, only on the first view, with 30 to 80 milliseconds between items. Do not animate actions that start from the keyboard. Repeated expressive motion becomes noise.
How to check: Count the springs in each view. More than two is a high severity problem.
Sleak already has this.

## Part M. Speed as part of the experience

This part is about performance. Speed is not only an engineering matter. People feel slowness, jumps and delays as bad design.

### 1. Direct actions answer in under a tenth of a second
Show the result of selecting, toggling, sorting and dragging within 100 milliseconds. Handle input events within 50 milliseconds. Under a tenth of a second, people feel they act on the data itself.
How to check: Trace the time from click to paint for these handlers.
Sleak has part of this.

### 2. Respect the frame budget
Keep script work in each animation frame to 10 milliseconds or less. The browser needs about 6 milliseconds of each 16 millisecond frame to draw.
How to check: Trace animations. No frame has more than 10 milliseconds of script.
Sleak does not have this yet.

### 3. Break up long tasks
Keep each main thread task under 50 milliseconds. Yield to the browser between pieces. Do the visible update first. Defer analytics and saves. Long tasks delay input.
How to check: No task around an interaction is longer than 50 milliseconds.
Sleak does not have this yet.

### 4. Meet the Core Web Vitals for real users
Core Web Vitals are three speed scores from Google. The largest content must show in 2.5 seconds or less. Response to input must take 200 milliseconds or less. Layout shift must be 0.1 or less. Measure these for three out of four real visits, on mobile and desktop separately. Use real user data, because lab runs miss real devices and networks.
How to check: Set up a dashboard of real user data, split by device type.
Sleak does not have this yet.

### 5. Reserve space for everything that arrives late
Give images and video a width and height, or an aspect ratio. Reserve a minimum height for embeds and late blocks. Never insert content above what the person is reading. Late content pushes the page and causes wrong clicks.
How to check: Slow the network. No visible shift occurs when late blocks arrive. Check that every image and video has dimensions.
Sleak has part of this.

### 6. Fonts must not reflow
Make font loading not move the text. Either let the fallback font stay when the real font is late, or use a fallback font tuned to match the metrics of the real one. Also preload the fonts that matter most. A font swap shifts text.
How to check: Load the page on a slow network. No reflow occurs when the fonts arrive.
Sleak does not have this yet.

### 7. Do not lazy load the main image
Lazy loading means loading an image only when needed. Never do it for the image that is likely the largest on first view. Give that image high fetch priority. Do this for one or two images at most. Lazy loading it delays the main paint.
How to check: The largest image on first view has no lazy loading.
Sleak does not have this yet.

### 8. Make writes fast
Aim for saves and deletes to finish in under 500 milliseconds, for nineteen out of twenty requests. Slower writes need extra feedback and feel laggy.
How to check: Track the slow end of the latency on endpoints that change data.
Sleak does not have this yet.

### 9. Make Back instant
Keep pages eligible for the browser back and forward cache. Then Back restores the page at once, with no reload and no shifts.
How to check: The browser developer tools test for this cache passes.
Sleak does not have this yet.

### 10. Design for weak networks
Test the key flows on a throttled slow connection. Cut the number of page loads per task. Keep pages light. Each load on a weak network is slow.
How to check: Count the page loads per task on a throttled run.
Sleak does not have this yet.

### 11. Store offline data in the right place
Keep the app shell in the cache storage. Keep user data in the structured browser database. Remember that the storage quota is shared for the whole site. The wrong store gets deleted or does not fit the data.
How to check: Test offline. The shell loads from the cache, and the data loads from the database.
Sleak does not have this yet.

### 12. Prefetch when the person shows intent
Load or pre-render the likely next page when the person hovers, focuses, or scrolls it into view. Then navigation feels instant.
How to check: The network log shows the prefetch before the click.
Sleak does not have this yet.
## Part N. Words on the screen

This part is about the words in the product. It covers titles, buttons, errors, numbers, dates and money.

### 1. Start with the action or the status
Begin every screen and message with the action, the thing, or the status. Do not start with "Welcome to". People read the first few words and skip the rest.

How to check: Search the product for "Welcome to" and for other empty openers.

Sleak already has this.

### 2. Title and main button explain the screen
Make the title and the main button explain the screen on their own. Most people read only those two things.

How to check: Hide everything else on the screen, then see if the purpose is still clear.

Sleak already has this.

### 3. One job per text, one instruction per line
Give each piece of text one job. Keep helper text to one line. Put each instruction on its own line or its own step. This is easier to scan and easier to remember.

How to check: Look at every paragraph and make sure it holds only one instruction.

Sleak already has this.

### 4. Plain, literal and active
Use plain, familiar words. Use active voice. Say things in a positive way. Avoid idioms, metaphors, double negatives and long nested clauses. Figurative language blocks people with reading or language difficulties. It also translates badly.

How to check: Run a copy check for passive voice, idioms and double negatives.

Sleak has part of this.

### 5. Keep sentences short
Split any sentence that is longer than 25 words. Explain every technical term and every short form the first time it appears. Short, plain text reads faster.

How to check: Run a word count check at 25 words, and make sure every short form is explained or on a known list.

Sleak does not have this yet.

### 6. Use the users' words, one word per idea
Use the words your users use. Pick one word for each idea and use it everywhere in the product. Nobody should wonder if two words mean the same thing.

How to check: Keep a glossary for the screen text, then search for other words that mean the same thing.

Sleak does not have this yet.

### 7. Match the tone to the moment
Change the tone to fit the reader's state. Be neutral and helpful when something goes wrong or confuses people. Be warm and short on success. Be serious and exact for money, security and actions that destroy things. One tone cannot fit every moment.

How to check: Make sure each kind of message has a written tone level.

Sleak does not have this yet.

### 8. Clear before clever
Be clear before you are funny. Do not use jokes, the word "Oops" or exclamation marks in errors, alerts, billing or destructive actions. A cheerful voice on a failure sounds like mockery.

How to check: Search the error texts for exclamation marks, "oops" and "whoops".

Sleak has part of this.

### 9. Say what went wrong and how to fix it
Tell the person what went wrong and how to fix it. For an empty field, give an instruction, for example "Enter your email". For a broken rule, describe the rule, for example "Name must be 35 characters or less". Write one message for each kind of failure. A generic message gives the person nothing to do.

How to check: Make sure each validation rule has its own message with a fix.

Sleak already has this.

### 10. No blame words
Avoid the words "invalid", "illegal", "forbidden", "you forgot", "please" and "sorry" in error texts. Blame and filler slow people down and annoy them.

How to check: Search the error texts for that list of words.

Sleak has part of this.

### 11. Keep the codes, but never show a bare code
Keep the exact error codes and field names. Never show a code without a plain explanation next to it. Codes help the support team. Alone, they help nobody.

How to check: Make sure no message is only a code.

Sleak already has this.

### 12. Make link text specific
Make link text specific and put the key word first. Never write "Click here" or "Read more". Say when a link opens a new tab. People often read links out of context, for example in a list of links.

How to check: Search the link texts for "click here", "read more" and "here".

Sleak already has this.

### 13. Say "select", not "click"
Use "select" or "choose" in instructions. Not everyone uses a mouse. Some people use a keyboard, a finger or their voice.

How to check: Search the instruction texts for the word "click".

Sleak does not have this yet.

### 14. Sentence case, and short lists
Write titles, labels and buttons in sentence case. That means only the first word and proper names start with a capital letter. Give each list a lead in line, and keep each item to one sentence. The structure stays the same everywhere, so it is easy to scan.

How to check: Run a style check on headings and labels.

Sleak already has this.

### 15. One style for numbers
Write numbers as digits. Add a thousands separator above 999. Put a zero before a decimal point. Write the percent sign for percentages. Numbers in one style are faster to scan.

How to check: Run a number format check on the screen texts.

Sleak has part of this.

### 16. Dates and times that cannot be misread
In written text, spell out the month, for example "2 June 2017" or "June 2, 2017". Use the word "to" for a range. The date 03 04 02 means different days in different countries. Rules for formatting by language and for time zones live in other principles of this list.

How to check: Make sure no date is built by hand in numbers, and that every scheduled event shows a time zone.

Sleak does not have this yet.

### 17. One style for money
Put the currency first. Show decimals only when they are not zero, for example 20 dollars and 19.99 dollars. Use the words million and billion for big amounts. Money in one style reads faster.

How to check: Run a currency format check.

Sleak does not have this yet.

### 18. Explain numbers in words
Add a plain sentence to each key number. Add a short summary to long content. Some people cannot read numbers or long text easily.

How to check: Make sure every main metric has a sentence that explains it.

Sleak does not have this yet.

### 19. Be specific, not vague
Use exact numbers, names and units. Remove any claim you cannot back with a number. Vague claims make people trust you less.

How to check: Make sure every claim has a figure, or remove the claim.

Sleak already has this.

### 20. Cut filler and machine sounding text
Remove empty openers, recaps, big boasts, forced lists of three, chatbot habits and too many long dashes. Never remove a negation, a unit or legal text. Filler hides the point and sounds generated.

How to check: Read your own text against a list of machine sounding habits before anyone else sees it.

Sleak already has this.

### 21. Parallel items, parallel form
Give items that sit side by side the same grammar and a similar length. Show at most about five items in a visible list. Matching form is faster to scan.

How to check: Make sure sibling cards and list items share one structure.

Sleak already has this.

### 22. Ask for permission directly
Ask directly, for example "Allow notifications", and offer a Skip. Do not write "Would you like to". A direct question is faster to answer.

How to check: Search the texts for "Would you like".

Sleak already has this.

### 23. Proofread and check links
Run a spelling check and a broken link check in the automatic build. Typos and dead links quickly hurt trust.

How to check: Make sure the automatic build has a spelling step and a link step.

Sleak does not have this yet.

## Part O. Accessibility

This part is about making the product work for people who use a keyboard, a screen reader, voice control or a magnifier. Many rules come from the Web Content Accessibility Guidelines. After this first mention, this text calls them the accessibility rules.

### 1. Meet the accessibility rules at level double A
Meet the accessibility rules at level double A on every screen. Check by keyboard, with a screen reader and in the accessibility tree. Do not rely only on automatic tools. Automatic tools find only part of the problems.

How to check: Run an automatic scan in every build, and do a manual keyboard and screen reader pass for each release.

Sleak already has this.

### 2. Every control has a name
Give every control a name that assistive tools can read. Icon buttons need a text label. Inputs need a real label. Meaningful images need a text description. Pure decoration gets an empty description. A control without a name is invisible to screen reader users and voice users.

How to check: Dump the accessibility tree and make sure no button or link has an empty name.

Sleak already has this.

### 3. The name contains the visible label
Make the hidden name include the visible label text, ideally at the start. People using voice control say the words they see on the screen.

How to check: Run a script that tests if the visible text is part of the accessible name.

Sleak does not have this yet.

### 4. Use native elements first
Use the built in button, link, input, dialog and disclosure elements before you add special roles. When you add a role, build all of its keyboard behavior too. A role is a promise. Wrong markup is worse than none.

How to check: Search for custom roles on generic boxes, and make sure each one has the matching keys and states.

Sleak already has this.

### 5. Show focus, never hide it
Show a visible focus mark on every control. Never remove the outline unless you add a replacement. As a house target, make the focus mark at least two pixels thick around the control. Also make it clearly different from the unfocused look, at a contrast of at least three to one. Note that this stricter target belongs to the top level of the accessibility rules, not the level double A.

How to check: Tab through every control and take screenshots, and run a script that compares the focused and unfocused pixels of the same control.

Sleak already has this.

### 6. Sticky bars must not cover focus
Keep the focused item at least partly visible under sticky headers, sticky footers and banners. Add scroll padding for this. A hidden focus makes the page look frozen.

How to check: Tab through a long page with sticky bars, at normal zoom and at two hundred percent zoom.

Sleak does not have this yet.

### 7. Focus order follows reading order
Make the order in the code match the order on the screen. Never use a positive tab order number. Put new content right after the control that opened it. Random focus jumps break the mental model.

How to check: Search for tab order numbers above zero, then tab through and compare with the reading order.

Sleak has part of this.

### 8. One tab stop per widget group
For tabs, toolbars, lists, radio groups and grids, put only one item in the tab sequence. Move inside the group with the arrow keys. Otherwise people tab through every single item.

How to check: Tab into the widget. You should get one stop. The arrows move inside. Tab leaves the widget.

Sleak does not have this yet.

### 9. No keyboard traps
Make every control work by keyboard. Let focus leave every widget. Support Escape, the arrow keys, Enter and Space in the usual way. One trap can block the whole page.

How to check: Tab through the whole page without a mouse.

Sleak already has this.

### 10. Never drop focus to the page body
When a dialog closes, or when the focused item is deleted, move focus to the control that opened it or to the next logical item. Focus on the page body strands keyboard and screen reader users.

How to check: Delete the focused row and close every dialog, then make sure the focus is not on the page body.

Sleak does not have this yet.

### 11. Let people control single key shortcuts
Let people turn off or remap shortcuts that use a single character. Or make those shortcuts work only while their component has focus. Voice and keyboard users can trigger them by accident.

How to check: List every single key shortcut with its setting or its scope.

Sleak does not have this yet.

### 12. Structure is real markup
Use one main heading and do not skip heading levels. Use landmarks, real lists and table headers. Write headings and links that make sense out of context. Screen reader users move around by structure.

How to check: Audit the heading outline and the landmarks.

Sleak already has this.

### 13. Declare the language
Set the language of the page, and of any passage in another language. Screen readers choose the pronunciation from it. Browsers choose the word breaks from it.

How to check: Make sure the page has a valid language setting.

Sleak does not have this yet.

### 14. Reflow at a narrow width
Make the content work at 320 pixels wide. That equals zoom at four hundred percent on a wide screen. Scrolling should go in one direction only. Maps, data tables and editing toolbars are exceptions. Low vision users zoom in instead of scrolling sideways.

How to check: Set a viewport of 320 by 256 pixels, and make sure text pages do not scroll sideways.

Sleak has part of this.

### 15. Survive the user's own text spacing
Let boxes grow when users set their own spacing. The values are a line height of one and a half times the text size, paragraph spacing of two times, letter spacing of twelve hundredths of the text size, and word spacing of sixteen hundredths. People with dyslexia often change these settings.

How to check: Apply those four values and make sure no text is cut off.

Sleak does not have this yet.

### 16. Time limits can be extended
For any time limit, let people turn it off, or adjust it to at least ten times the default. Or warn them before it ends and give at least 20 seconds to extend it with a simple action. They must be able to extend it at least ten times. Restore the state after a timeout. Slower users need more time.

How to check: Let a session run to the warning, then make sure the extend action stays for at least 20 seconds and works ten times in a row.

Sleak does not have this yet.

### 17. Do not lock the screen direction
Support both upright and sideways screens, unless one direction is truly essential. People with a mounted device cannot rotate it.

How to check: Rotate the emulator and make sure the layout works both ways.

Sleak does not have this yet.

### 18. Design for magnifier users
Keep related actions and their feedback close together. Align the main actions to the left. Magnifier users see only a small part of the screen at a time.

How to check: At four hundred percent zoom, make sure the feedback for an action is in view of the action.

Sleak already has this.

### 19. Every visual cue has a twin for assistive tools
Give every visual cue and every motion cue an equivalent that code can read. Examples are the invalid state, the expanded state, the current item and live announcements. Screen readers do not see styling.

How to check: For each visual state, make sure the accessibility tree shows a matching property.

Sleak already has this.

### 20. Automate what you can
Run an automatic accessibility scan and the contrast script in every build. Fail the build on new violations. It is cheap to catch regressions early.

How to check: Make sure the automatic build has an accessibility step.

Sleak has part of this.

### 21. Build accessibility into the shared components
Put focus, names, roles and keyboard support into the shared component library. Do not rebuild them on each screen. Then one fix reaches every use.

How to check: Make sure the tests of each component cover its keyboard use and its name.

Sleak already has this.

### 22. Same function, same name everywhere
Give parts with the same function the same label, the same icon and the same hidden name on every page. Use one word, for example "Search", and not "Search" here and "Find" there. The accessibility rules require this, and people learn controls by their name and icon.

How to check: Collect the hidden names of controls by function across all pages, and make sure each function has one name and one icon.

Sleak does not have this yet.

### 23. Captions on recorded video
Add captions to all recorded audio in video, for example tutorials, clips and highlights. The exception is a video that is clearly labeled as an alternative to text. Deaf and hard of hearing people, and people who watch on mute, miss the audio otherwise.

How to check: Make sure every video has a captions track or burned in captions.

Sleak does not have this yet.

## Part P. Inclusion and other languages

This part is about people who are different from you, and about other languages, scripts, time zones and writing directions.

### 1. Name who is left out
In every design review, ask who cannot use this and why. Write down the answer. People get left out when we solve problems with our own bias.

How to check: Make sure the review notes have a line about exclusion.

Sleak does not have this yet.

### 2. Solve for one, then extend to many
Start with people who have a permanent disability. Then extend the solution to people with a temporary limit, and people in a limiting situation. The result serves everyone. For example, one arm in a cast is a temporary limit, and a baby in the other arm is a situation.

How to check: For each feature, list one permanent, one temporary and one situational user.

Sleak has part of this.

### 3. Test with many kinds of people
Include screen reader users, keyboard only users, zoom users, voice control users and non native speakers in your research. Do it throughout the process. Automatic checks do not replace real people.

How to check: Make sure the test plan names these groups.

Sleak does not have this yet.

### 4. Serve both beginners and experts
Give beginners explanations and give experts shortcuts. Test on a low end device too. Products fail when they assume one narrow kind of user.

How to check: Make sure each core task has a visible path and a shortcut.

Sleak does not have this yet.

### 5. Expect longer text in other languages
Plan for translations that are two to three times longer for text of up to 10 characters. Plan for 30 to 100 percent longer for longer text. Avoid boxes with a fixed width. Short text grows the most.

How to check: Test with fake translations that add 40 percent, and 300 percent for short labels, and make sure nothing is cut off.

Sleak does not have this yet.

### 6. Tall scripts and long words
Leave enough height for Thai, Arabic, Chinese and Japanese. Allow long words that cannot be broken, for example German compound words. Taller letters and long words break tight layouts.

How to check: Render sample text in these scripts.

Sleak does not have this yet.

### 7. Do not shorten words to fit
Fix a lack of space with a flexible layout. Do not shorten words. Some languages cannot shorten words well.

How to check: Search the texts for shortened words made only to fit.

Sleak does not have this yet.

### 8. Use start and end, not left and right
Use start and end for spacing and alignment. Do not use left and right. Then the layout flips on its own for languages that read from right to left.

How to check: Search the style rules for left and right, then switch the page direction and inspect it.

Sleak does not have this yet.

### 9. Set the text direction in the markup
Set the direction on the page for right to left languages. Let the browser choose the direction of text that users type. Isolate names that you insert into other text. Otherwise mixed direction content shows in the wrong order.

How to check: Test Arabic and Hebrew names in chat and in form fields.

Sleak does not have this yet.

### 10. Mirror only icons that show direction
In right to left languages, mirror icons that show direction, such as back, forward and progress. Do not mirror other icons, such as play, clock, check mark and logos. Wrong mirroring changes the meaning.

How to check: Review the whole icon set in a right to left screenshot.

Sleak does not have this yet.

### 11. Format by the user's locale
Format dates, times, numbers and money with the built in formatting tools for the user's locale. Never build numeric dates by hand. The date 03 04 02 means different days in different countries. Separators and order differ by locale.

How to check: Search for hand built date and number strings, and test American English, British English, German and Japanese.

Sleak does not have this yet.

### 12. Real plural forms
Give zero, one and many their own words, for example "No results", "1 result" and "5 results". Use a plural tool for this. Never write "result" with a bracketed s. Some languages have up to six plural forms, for example Russian, Arabic and Welsh. Keep the sentence structure the same across the forms. "1 results" looks careless.

How to check: Render the counts 0, 1, 2 and 5, search for a bracketed s, and test the counts 0, 1, 2, 5 and 21 in Russian.

Sleak does not have this yet.

### 13. Never glue sentences together
Translate whole sentences with placeholders for the changing parts. Never join fragments together in code. Word order is different in each language.

How to check: Search for text joining around translated text.

Sleak does not have this yet.

### 14. Let users adapt the interface
Offer settings for motion and density. Offer a simplified mode where it helps. Never block browser extensions, password managers or assistive tools. Adapting the interface helps many people with thinking and memory difficulties.

How to check: Make sure the settings include motion and density, and that browser extensions still work.

Sleak does not have this yet.

### 15. Relative time for recent events, exact time on demand
Show recent times in a relative way, for example "5 minutes ago". Show the exact time on hover and to assistive tools. Use exact times when people need the exact moment. Relative time reads fastest. Exact time helps people find and match events.

How to check: Make sure every relative time is a proper time element that carries the exact time as a title.

Sleak does not have this yet.

### 16. Fixed steps for relative time
Use one fixed scale. Under 60 seconds, say "Now". Then use minutes, hours, days up to 31, weeks, months and years. Use "In" plus a number and a unit for the future. Let the built in formatting tool produce the words, so words like "yesterday" are translated. One scale keeps all times consistent.

How to check: Render offsets of 30 seconds, 5 minutes, 3 hours, 2 days, 3 weeks, 5 months and 2 years in two languages, and compare with the steps.

Sleak does not have this yet.

### 17. Exact times carry the time zone
Show every exact time that people act on with its time zone or its offset from universal time. This includes schedules, logs and stream start times. Show universal time itself with its name. Default to the viewer's zone. A time without a zone is unclear for anyone in another zone.

How to check: Look at every exact time on screen and make sure each one has a zone or an offset.

Sleak does not have this yet.

### 18. Durations in the unit that matters
Show billed or limited durations in the unit used for the bill or the limit. Write "32 hours", not "1 day, 8 hours". Mixed units force people to convert in their head.

How to check: Make sure the usage and quota screens use the billing unit.

Sleak does not have this yet.

## Part Q. How people think

This part is about how people think, remember and decide. It uses well known laws of design and research on mental models.

### 1. Review with the ten heuristics
Review every flow with Nielsen's ten usability rules of thumb. They are status, match with the real world, user control, consistency, error prevention, recognition, flexibility, minimalism, error recovery and help. They catch most usability problems at a low cost.

How to check: Make sure each review lists findings per rule of thumb, with a severity.

Sleak does not have this yet.

### 2. Recognition beats recall
Keep options, recent items and history visible. Never make people remember a value, a command or a gesture from another screen. It is easier to recognize something than to recall it.

How to check: Make sure no flow needs a value from an earlier screen, and that every gesture has a visible cue.

Sleak does not have this yet.

### 3. Group by meaning, not by the number seven
Group content in small, meaningful chunks with headings. Never use the old "seven plus or minus two" idea as a hard limit. Memory capacity varies. Chunks make scanning faster.

How to check: Make sure each group is justified by its meaning.

Sleak has part of this.

### 4. Cut needless mental load
Remove decoration and extra controls that do not help the task. Extra load is wasted effort.

How to check: Ask of each element, "What task does this support?"

Sleak has part of this.

### 5. Fewer choices when speed matters
Cut the number of options at decision points. Split complex tasks into steps. Highlight a recommended option. This is Hick's law. Decision time grows with the number of options.

How to check: Count the options at each decision point, and make sure big menus have grouping or search.

Sleak already has this.

### 6. Compare side by side
Show options that people compare next to each other, for example price tiers and plans. Align their attributes and feature one option. This eases the decision and fights choice overload.

How to check: Make sure comparable options share one view with aligned rows.

Sleak does not have this yet.

### 7. Reveal in steps, but only two levels
Show the common options first. Put the advanced options behind one clearly labeled control. Choose the split from usage data. Stop at two levels. Three or more levels lose people.

How to check: Make sure no option sits more than two steps deep, and that the split is backed by data.

Sleak has part of this.

### 8. Big and near
Make frequent and main targets larger and closer to where the pointer or the thumb already is. This is Fitts's law. Reach time falls as targets get bigger and closer.

How to check: Make sure the main action is larger than the others and sits near the related content.

Sleak already has this.

### 9. Follow conventions
Use familiar patterns. Invent a new pattern only when you have evidence that it is clearly better, and explain it. This is Jakob's law. People spend most of their time in other products.

How to check: Make sure each new pattern records the convention it replaces and the evidence.

Sleak already has this.

### 10. Bridge a redesign
When you change an interface people know, offer a temporary way back to the old one, or a guided tour of the change. People adapt step by step, and this keeps them.

How to check: Make sure each big redesign has an opt out period or a guide to what changed.

Sleak does not have this yet.

### 11. Learn the mental model first
Find out how users think before you design. Use think aloud tests and card sorting. When the model and the product do not match, change the system or the labels. Users' models differ from the designer's.

How to check: Make sure the research notes list the expected model for each key concept.

Sleak has part of this.

### 12. Do not break expectations
Do not preselect add ons. Do not put several search boxes on one page. These break the user's mental model and feel deceptive. The rule for the back button lives in another part of this list.

How to check: Make sure each page has one search, and no paid add on is preselected.

Sleak does not have this yet.

### 13. The product itself teaches the model
Make the interface show how the main object works. Norman calls this the system image. People learn from the system, not from the designers.

How to check: After five minutes, a new user can explain the main object in one sentence.

Sleak does not have this yet.

### 14. Signifiers show what is possible
Make every possible action visible with a signal. A signal can be a button shape, a handle, a label or a cursor. An action nobody notices does not help.

How to check: A new user can point to every clickable item without help.

Sleak has part of this.

### 15. Natural mapping
Arrange controls in the same layout or order as the things they change. Good mapping removes the need for labels and memory.

How to check: Make sure the position or order of each control matches the position or order of its effect.

Sleak does not have this yet.

### 16. Constraints and forcing functions
Use constraints to guide people to the right action. Constraints can be physical, cultural, meaning based or logical. For dangerous steps, use forcing functions. These force a safe order, for example a lock that must be opened first. Constraints prevent wrong actions without any instructions.

How to check: Make sure each high risk action names its constraint.

Sleak does not have this yet.

### 17. Slips need guards, mistakes need clarity
A slip is the right goal with the wrong action. Fix slips with constraints, defaults and undo. A mistake is the wrong goal. Fix mistakes with clearer models, labels and previews. The two kinds of error need different fixes.

How to check: Make sure each repeated error is sorted as a slip or a mistake and has the matching fix.

Sleak does not have this yet.

### 18. The system absorbs the complexity
Move unavoidable complexity into the system, with defaults, inference and automation. Do not push it onto the user. This is Tesler's law. Complexity cannot be removed, only moved.

How to check: For each complex task, list what the system does for the user.

Sleak does not have this yet.

### 19. Polish the vital few
Spend most of your design effort on the features that most people use. Pick them from usage data. This is the Pareto idea. About eighty percent of use comes from twenty percent of the features.

How to check: Make sure the top features by use are polished before the rarely used ones.

Sleak does not have this yet.

### 20. Show progress toward the goal
Show progress in tasks with many steps. Consider a head start, where the first step is already counted as done. People speed up as they get near a goal.

How to check: Make sure every flow with more than two steps shows progress.

Sleak has part of this.

### 21. Mark unfinished work
Mark incomplete tasks, for example with a draft badge or a resume prompt. Offer a one click way to resume. Unfinished tasks stay in the mind, and people come back to them. This is the Zeigarnik effect.

How to check: Interrupt a flow and make sure the interface shows it as resumable.

Sleak does not have this yet.

### 22. Signal that more exists
Show a peek, a count or an arrow when content continues past the visible area. People explore only what they can tell exists.

How to check: Make sure every scrolling or paged region shows a hint of more.

Sleak does not have this yet.

### 23. Design the peak and the end
Name the best moment and the last step of each journey. Craft both with care. Fix the worst moments first. People judge an experience by its peak and its end.

How to check: Make sure the journey map names the peak and the end of each flow.

Sleak does not have this yet.

### 24. Prevent complexity early
Write down the simpler alternative you considered in every new feature proposal. Avoiding complexity is cheaper than hiding it later.

How to check: Make sure each proposal has a section named "simpler alternative".

Sleak does not have this yet.

## Part R. Trust, ethics and tricks to avoid

This part is about earning trust and not tricking people. It covers hidden costs, fake pressure, consent and privacy. It also covers dark patterns. These are design tricks that push people into choices that hurt them.

### 1. Four trust factors
Deliver four things. First, good design quality. Second, upfront disclosure. Third, content that is correct and current. Fourth, links to outside proof, such as reviews and references. Research by the Nielsen Norman Group shows these four drive credibility.

How to check: Keep a checklist of the four, with evidence for each.

Sleak does not have this yet.

### 2. Disclose costs and policies up front
Show contact details, the base price, fees, shipping and the return or cancel policy before the last step. Show the value before you ask for a sign up. Hidden information destroys trust.

How to check: Make sure every cost part is visible before the pay button.

Sleak does not have this yet.

### 3. No sneaking and no hidden subscriptions
Show the full price and every repeating charge before the person commits. Never add items or enroll people in silence. Otherwise people choose on false information.

How to check: Walk through checkout. The total and the repeat schedule are shown, and the cart holds only chosen items.

Sleak does not have this yet.

### 4. Leaving is as easy as joining
Make cancel, delete account, unsubscribe and opt out as easy as sign up. Use the same channel, and add no unrelated forced step. Obstruction traps people. The European privacy law also says withdrawing consent must be as easy as giving it.

How to check: Count the steps to cancel and the steps to sign up. Cancel must take the same number or fewer.

Sleak does not have this yet.

### 5. No fake urgency, scarcity or social proof
Show only real stock, real deadlines and real reviews. Never invent timers, counts or activity alerts. Made up pressure manipulates decisions.

How to check: Make sure each timer, count and testimonial traces back to a real data source.

Sleak does not have this yet.

### 6. No guilt wording and no nagging
Write neutral decline options, for example "No thanks". Avoid tricky wording. Keep dismissed prompts dismissed. Guilt and repetition steer people against their own interest.

How to check: Read every opt out label aloud, and make sure dismissed prompts do not return in the same period.

Sleak does not have this yet.

### 7. Equal weight for consent choices
Give accept and decline the same size and the same visual weight in consent and privacy choices. Label ads as ads. Visual tricks hide the real choice. This is the one place where the "scarce accent" rule must not pick a winner.

How to check: Make sure accept and decline have the same size and contrast.

Sleak does not have this yet.

### 8. Comparable prices and real money
Show prices in units that people can compare. Show the real money cost next to any virtual currency. Hidden comparisons hide the real cost.

How to check: Make sure unit prices match, and that virtual items show the money equivalent.

Sleak does not have this yet.

### 9. Honest defaults
Leave marketing, add on and data sharing options unchecked by default. Pre fill only what the person is likely to want. Preselection is a known deceptive pattern.

How to check: Make sure every opt in checkbox starts unchecked.

Sleak does not have this yet.

### 10. Stopping points, not addiction
Do not build loops that exploit compulsion. Give people natural stopping points and usage controls. Engagement bought with wellbeing erodes trust.

How to check: Make sure each engagement loop has a stop point and an off switch.

Sleak does not have this yet.

### 11. Consent is separate and recorded
Present consent as its own clear control in plain language, separate from the terms. Keep a record of it. The European privacy law requires consent that is easy to tell apart and can be shown later.

How to check: Make sure a consent log exists, and that the consent control is not inside the terms.

Sleak does not have this yet.

### 12. No bundled consent
Do not make the service depend on consent to processing that it does not need. Bundled consent is not freely given.

How to check: Make sure each data use that is not essential is optional, and that the service works without it.

Sleak does not have this yet.

### 13. Private by default
Collect only the data you need for each purpose. Keep it only as long as you need it. Make new profiles and new content non public by default. This is the idea of privacy by design and by default in the European privacy law.

How to check: Make sure the data inventory maps each field to a purpose and a retention time, and that new items start private.

Sleak does not have this yet.

### 14. Ask for permissions in context
Ask for camera, location or notification permission at the moment you need it. Explain the benefit first. Keep the feature usable if the person says no. Prompts out of context get denied, and they are hard to ask again.

How to check: Make sure no permission prompt appears on first load.

Sleak has part of this.

### 15. Show who can see it
Show the visibility of shared content, for example private, team or public. Show it next to the content and before the person shares. People must not expose data by accident.

How to check: Make sure every shareable object shows its visibility.

Sleak does not have this yet.

### 16. Game mechanics serve the user's goal
Use points, streaks and badges only to show progress toward a goal the user chose. Never use them to punish a break or to push engagement for its own sake. Let people hide them. Game mechanics tied to the product's goals, and not the user's, turn into compulsion loops.

How to check: Make sure each game mechanic names the user goal it reflects and has an off switch.

Sleak does not have this yet.
## Part S. Phones, touch and different devices

This part is about screens of every size, fingers instead of mice, and the habits of each device.

### 1. Change the layout by size, and keep every feature

Change the layout by how much room the window has. Do not change it by device type. Keep every feature reachable at every size. Window sizes vary a lot, and the line between phone and computer is blurry.

How to check: Test the smallest and the largest sizes first, and confirm every feature is reachable.

Sleak does not have this yet.

### 2. Screen size breakpoints are named choices

A breakpoint is a screen width where the layout changes. Pick a small fixed set of them and give each a name. Test at each one, and at the extremes, for example a very narrow phone and a very wide monitor. Random breakpoints create in-between sizes that nobody tested.

How to check: Search the style rules for any breakpoint that is not in the named set.

Sleak does not have this yet.

### 3. Let components adapt to their own space

Build reusable pieces so they react to the space they sit in. Do not make them react to the whole window. Use the whole window only for the outer page frame. A card should look right in a narrow side column and in a wide main area.

How to check: Cards and widgets change shape when their container changes, not only when the window changes.

Sleak does not have this yet.

### 4. Put the essentials first on small screens

On a phone, lead with what matters most. Weigh the cost of every extra element. Each added element pushes something else down the page, out of sight.

How to check: At a width of 360 pixels, the main task and the key data show without scrolling.

Sleak does not have this yet.

### 5. Keep controls away from screen edges

Add padding for notches and system bars at the edges of the screen. On desktop, do not put critical controls at the very bottom of a window. Notches and system bars cut off content. Desktop windows also get dragged partly below the screen edge.

How to check: Test on a phone emulator that has a notch. Confirm footer buttons are never covered.

Sleak does not have this yet.

### 6. Hover is a bonus, not a requirement

Apply hover styles only on devices that can really hover. Never hide an essential action behind hover. Touch screens cannot hover at all.

How to check: Turn on hover-less emulation in the browser tools. Confirm every action is still reachable.

Sleak has part of this.

### 7. Keep mobile input friendly

Keep text in phone inputs at least 16 pixels tall. Never block zoom. Tell the browser to treat taps as plain taps, so it does not wait for a double tap. Avoid autofocus on phones. Together, these stop surprise zooming, blocked zooming, and a keyboard that jumps up uninvited.

How to check: Test on an iPhone browser. Confirm the page setup does not block user scaling.

Sleak has part of this.

### 8. Give every gesture a simple alternative

Give every drag, swipe, pinch, or path gesture a single tap or click alternative. This follows the Web Content Accessibility Guidelines. Many people cannot drag or use two fingers. A keyboard option alone is not enough for the accessibility rule about dragging.

How to check: List every gesture in the product. Confirm each one has a button that does the same thing.

Sleak does not have this yet.

### 9. Make drag and drop visible and accessible

Show a grab handle and a grab cursor. Show a lifted copy of the item while it moves. Highlight the places where it can drop. Let neighbors slide aside in about a tenth of a second. Add a keyboard mode, where Space grabs, arrow keys move, and the screen reader announces each step. Also add a menu choice, such as "Move to". Dragging that is invisible or silent fails many people.

How to check: Reorder a list three ways. Use the mouse, use only the keyboard, and use the menu.

Sleak does not have this yet.

### 10. Shake and tilt actions need a button

Give every shake or tilt action an on-screen control. Add a setting to turn motion input off. Some people mount their device on a stand. Some have tremors. Both can trigger motion by accident, or cannot trigger it at all.

How to check: List every device motion handler. Confirm each has a button and an off switch.

Sleak does not have this yet.

### 11. Design for interruption

Save progress automatically on mobile. Make it easy to pick up where the person left off. Phone sessions are short, and calls and messages interrupt them all the time.

How to check: Close the app in the middle of a task and reopen it. Confirm the state comes back.

Sleak does not have this yet.

### 12. Use the device instead of typing

Offer the camera, the location, fingerprint or face unlock, and the system pickers where they fit. Typing on a phone is slow and easy to get wrong.

How to check: Forms offer the sensor option wherever one applies.

Sleak does not have this yet.

### 13. Forgive touch mistakes and offer undo

Make touch targets forgiving. Make taps that change something easy to undo. Accidental taps happen all the time on a phone.

How to check: Every destructive tap, and every tap that changes state, has an undo.

Sleak does not have this yet.

### 14. Respect the habits of each platform

On native platforms, follow that platform's own design guidelines. These cover navigation, controls, and gestures. People bring habits from the other apps on their device.

How to check: Each custom control names the platform control it replaces.

Sleak has part of this.

### 15. Make printed pages print cleanly

Give receipts, invoices, reports, and confirmation pages their own print look. Hide navigation and interactive parts. Keep the content easy to read on paper. People keep records by printing or saving as a document file. Printed menus and dark backgrounds waste ink and hide content.

How to check: Open print preview on each record page. Confirm there is no navigation, no dark fill, and nothing cut off.

Sleak does not have this yet.

## Part T. Charts and dashboards

This part is about showing data in pictures that people read correctly and quickly.

### 1. Dashboards read at a glance

Put the critical information on one screen. A person should read it at a glance, with little clicking. A dashboard has one job, which is to show the state of things.

How to check: Run a five second test. Viewers name the key status after five seconds.

Sleak does not have this yet.

### 2. Keep about five main elements

Keep about five main elements on each dashboard view. Make the most important number the largest, and put it at the top left. Group related numbers together. Set a different default view for each role. Too many elements hide what matters.

How to check: Count the top level widgets on each default view.

Sleak does not have this yet.

### 3. Use position and length for amounts

Use bars, lines, and dots to show quantities. Sort bars by value. People judge position and length more accurately than anything else.

How to check: Comparison charts use bars or lines. The bars are sorted.

Sleak does not have this yet.

### 4. Avoid charts that use area and angle

Avoid pie charts, donut charts, gauges, treemaps, and radar charts when people must compare values precisely. Use a pie only when one slice clearly dominates. Use a bullet chart, which is a thin bar against a target, instead of a gauge. Area and angle are hard for the eye to read.

How to check: Comparison views have no gauges and no pies with many slices.

Sleak does not have this yet.

### 5. No three dimensional charts

Never use three dimensional looks or bevel effects on charts. The perspective bends the values and makes bars look the wrong size.

How to check: The chart settings have no three dimensional option turned on.

Sleak does not have this yet.

### 6. Bars start at zero

Start bar and area axes at zero. If a line chart does not start at zero, mark that clearly. A cut off bar makes small differences look huge.

How to check: The bottom of every bar chart axis is zero.

Sleak does not have this yet.

### 7. Color does not mean amount

Use different hues only as a second hint, next to shapes or labels. For ordered data, use palettes built for order. These go from light to dark, or from one side to the other. People do not see hues as having an order.

How to check: View the charts in grayscale and in a color blindness simulation. They still make sense.

Sleak does not have this yet.

### 8. Label data directly

Write the series name right next to the data, not in a separate legend. Keep text horizontal. Use hover tooltips only for dense charts. A legend forces the eye to jump back and forth.

How to check: Charts with up to about five series have direct labels.

Sleak does not have this yet.

### 9. Chart marks must be easy to see

Give each meaningful chart mark a contrast of at least three to one against what is next to it. Where series differ only by hue, add patterns, markers, or values. A chart that depends on color alone fails people with color blindness. This follows the accessibility rules.

How to check: Turn the chart to grayscale. You can still tell each series apart.

Sleak has part of this.

### 10. Add small trend lines beside key numbers

Put a sparkline next to key metrics. A sparkline is a tiny line chart with no axes and no legend. Use a short time window, such as 7 or 30 days. Mark the latest point. The direction of change shows at a glance.

How to check: Each key number carries a sparkline.

Sleak does not have this yet.

### 11. Show change with a sign and an arrow

Show a change with an arrow, a plus or minus sign, and a percent. Do not use color alone. People with color blindness cannot read direction from color.

How to check: Every change figure has an arrow or a sign.

Sleak does not have this yet.

### 12. Give every chart a text version

Give each chart a short summary of its point. Also give access to the data behind it as a table. People who use a screen reader cannot see the picture.

How to check: Each chart has a caption and a link or toggle to its data table.

Sleak does not have this yet.

### 13. Match update speed to the dashboard type

Update operational dashboards all the time. Update analytical dashboards on a slower schedule. Say clearly which kind each dashboard is. The cost of updating should match how fast people must decide.

How to check: Each dashboard states its type and its refresh rate.

Sleak does not have this yet.

### 14. Shorten numbers only when space is tight

In charts, shorten a number, such as writing one thousand as 1k, only on axis labels and small tiles. Show the full number in the tooltip and in any data table. Full numbers cannot be misread.

How to check: Short forms appear only in tight spaces. Each one has its exact value in a tooltip.

Sleak does not have this yet.

## Part U. First use, help, settings and power users

This part is about helping new people start, helping everyone get answers, and helping experts work fast.

### 1. No forced tutorial at launch

Do not force a tour when the product opens. Use a walkthrough only for really new kinds of interaction. Make it hands on. People want to start, and they forget tutorials quickly.

How to check: No forced tour shows on first load. No tour is longer than three screens.

Sleak does not have this yet.

### 2. Help is in context and easy to dismiss

Show tips at the moment they are needed. Make them easy to close. Make them easy to find again, for example in a Help menu or a What's New page. Do not explain standard icons. Help works best when it appears when a person needs it.

How to check: Each help prompt has a dismiss button and a lasting way to get back to it.

Sleak does not have this yet.

### 3. Help pages are about tasks

Make help searchable. Make it reachable in two actions or fewer. Focus each page on one task, and write numbered steps. When someone needs help, it must be quick to use.

How to check: Help pages use numbered steps.

Sleak does not have this yet.

### 4. The first empty screen is the onboarding

Teach through the empty screens people see on first use. Add a short checklist and give the person a head start. Do not build a separate tutorial. Doing beats watching, and visible progress pulls people forward.

How to check: The first run view has a checklist with the first item already done.

Sleak does not have this yet.

### 5. Group settings by task and make them searchable

Group settings by what the person wants to do. Do not group them by how the system is built inside. Put the most changed settings first. Add search when there are more than about 20 settings. People look for settings by goal.

How to check: Settings groups use task names.

Sleak does not have this yet.

### 6. Settings show their effect and can reset

Preview the effect of a setting where you can. Say whether it applies at once or after Save. Offer a reset to the default. People need to know what changed and how to undo it.

How to check: Each settings page has a clear save model and a reset.

Sleak does not have this yet.

### 7. Add shortcuts for frequent tasks

Add keyboard shortcuts for frequent tasks. Never override standard shortcuts. Show them in menus and tooltips. Offer a cheat sheet, often opened with the question mark key. Support the modifier keys of both Mac and Windows. Shortcuts serve experts without confusing beginners.

How to check: A shortcut list exists, and it is checked for conflicts.

Sleak has part of this.

### 8. Give power users a command palette

In apps with many features, offer a command palette. Control plus K, or Command plus K on a Mac, opens it. It searches all commands and pages, even with typos. It shows each command's shortcut. Experts reach any action without hunting through menus.

How to check: Every menu action can be found in the palette.

Sleak does not have this yet.

### 9. Let people tailor what they use often

Let people customize their frequent actions, the metrics they see, and how often things update. Flexibility serves both beginners and experts.

How to check: Customization exists for the top frequent actions.

Sleak does not have this yet.

### 10. Set defaults for each role

Give each role a default view that shows what that role needs first. One default cannot fit every role.

How to check: The first screen of each role is defined.

Sleak does not have this yet.

## Part V. How to work and review

This part is about the way the design team works, tests, measures, and keeps quality high over time.

### 1. Context, audit, fix, verify

Work in this order. First learn the context. Then audit. Then fix. Then verify. Never skip the audit. Fixes without an audit miss the real problem.

How to check: Each report has all four sections.

Sleak already has this.

### 2. Verify on the real, rendered result

Verify on screenshots of the running app, and on the pixels that really appear. Do not verify on the source code. The cascade of style rules changes what people actually see.

How to check: Each finding has a screenshot.

Sleak already has this.

### 3. Make the smallest change that fixes the decision

Match the existing system. Make the smallest change that fixes the design decision. One strong decision beats many small tweaks.

How to check: The change touches only the decision named in the finding.

Sleak already has this.

### 4. Put a severity on every finding

Rate each finding as High, Medium, or Low. Base the rating on its effect on hierarchy, shape, and usability. Severity puts the work in order.

How to check: Each finding has a severity.

Sleak already has this.

### 5. Critique with a fixed rubric

Critique against stated goals, using a fixed rubric. The rubric covers the Sleak core rules, the ten usability heuristics, the five screen states, and accessibility. For big changes, use three to five independent reviewers. Critique based on taste cannot be repeated. One reviewer finds only about a third of the problems.

How to check: A rubric score sheet exists for each review.

Sleak has part of this.

### 6. Evidence beats assumption

Do exploratory research before design. Do evaluation research after. Replace one assumption with one fact in each round. Decisions that rest on evidence hold up better.

How to check: Each design round lists the assumption it tested.

Sleak already has this.

### 7. Measure the user experience

Track task success, time on task, error rate, and a satisfaction score. Two common scores are the Single Ease Question and the System Usability Scale. Track them for core flows, before and after each change. Keep tasks at or under the time people expect, by using autofill and defaults. Without numbers, you cannot tell if a change helped.

How to check: Each core flow has baseline numbers.

Sleak does not have this yet.

### 8. Repeated errors are design bugs

Track error events. If the same error happens three or more times in one attempt, treat it as a design defect. Errors show where the design is flawed.

How to check: Review the top five error events at each release.

Sleak does not have this yet.

### 9. Keep a friction log

Walk through each core flow. Write down every stop, every doubt, and every extra step. Remove avoidable friction from core flows. Match the difficulty to the skill of the user. Small frictions add up, and single screen reviews miss them.

How to check: A friction log exists for each core flow, and it lists no avoidable stop.

Sleak does not have this yet.

### 10. Test with real people, early

Build the cheapest prototype that can answer the question. Test it with real users early and often. Late testing makes fixes expensive.

How to check: Each feature has a test note before the build starts.

Sleak already has this.

### 11. Reuse before you build new

Search the existing components and patterns before you build a new one. Keep new ones consistent with the set. Reuse reduces drift.

How to check: Each proposal for a new component names the existing ones that were searched.

Sleak already has this.

### 12. Lint the design system

Run an automatic check for raw colors, spacing, corner radii, shadows, layer order numbers, and animation times that are not from the design tokens. A design token is a named design value. Make the build fail when a new one appears. Drift is cheapest to stop when the code is committed.

How to check: A token check runs in the automatic build.

Sleak has part of this.

### 13. Question the brief first

Before you design, ask the open questions in numbered rounds. Offer a recommended answer for each. Stop when none are left. Hidden assumptions cause rework.

How to check: The brief has a list of resolved questions.

Sleak already has this.

### 14. Test the realistic worst case

Review every screen with real data that is long, missing, or extreme. Check every theme. Check with text enlarged to 200 percent. Check at a width of 320 pixels. The happy path hides most defects.

How to check: The review checklist includes all these renders.

Sleak does not have this yet.

### 15. Keep one source for tokens, in a standard format

Store the design tokens once, in the open format from the Design Tokens Community Group. Make the design tool variables and the code both come from that one file. Two hand kept copies drift apart. A standard format lets different tools exchange tokens.

How to check: The repo has one tokens file in that format. The style variables and the design tool variables are generated from it in the automatic build.

Sleak does not have this yet.

### 16. Five users per round, several rounds

Run small usability tests with about five users per round. Spend the budget on several rounds, and retest after each redesign. Experts disagree a little here on the exact numbers, but this is the widely used view. In the Nielsen model, five users find about 85 percent of the problems. Fixes need their own test.

How to check: The research plan shows rounds of about five users, with a retest after changes.

Sleak does not have this yet.

### 17. Track UX debt like technical debt

Log user experience debt in the product backlog. Record its severity, how often it happens, and the journey stage. Set aside a fixed share of each work cycle to pay it down. This debt grows and gets more expensive the longer it waits.

How to check: The backlog has a UX debt label with severity fields. Each cycle closes some items.

Sleak does not have this yet.

### 18. Look for UX debt on a schedule

Review the interface, the copy, the information structure, the accessibility, and the journey consistency for debt at a fixed interval. Use test findings, support reports, and analytics as inputs. Record planned A and B test differences, so they are not counted as debt. Debt stays invisible until someone looks for it on purpose.

How to check: A recurring debt review exists, and its inputs are listed.

Sleak does not have this yet.

## Part W. Live streaming and overlays

This part is about the graphics that sit on top of a live video stream, such as alerts and text boxes.

### 1. Keep overlays inside the safe area

Keep overlay text and key graphics inside a margin of 5 percent on each edge of the frame. This is called the graphics safe area. Keep nothing essential inside the outer 3.5 percent. This is called the action safe area. Players, platforms, and capture scaling crop the edges. Text at the edge is the first thing to vanish.

How to check: Lay a 5 percent safe area guide over a screenshot of the scene. No text crosses it.

Sleak does not have this yet.

### 2. Overlays must read at a glance, from far away, and in low quality

Design overlays for a viewer who glances from across a room, or who watches on a phone. Use few words, large type, and a high contrast backing plate. Test at a lower resolution. Viewers see the stream small, compressed, and only briefly. Detail that works on the designer's monitor disappears.

How to check: Shrink a scene screenshot to 480 pixels tall. View it at arm's length. Every overlay message reads in one glance.

Sleak does not have this yet.

### 3. Overlay text must survive any background

Put overlay text on a solid or nearly solid plate, or give it a strong outline. The game or camera behind it changes every frame. Contrast measured on one frame can fail on the next.

How to check: Place the overlay over the brightest and the darkest scenes. The text passes a contrast of 4.5 to one on both.

Sleak has part of this.

### 4. Alerts must never flash

Keep stream alerts and celebration effects at three flashes per second or fewer. Avoid large, saturated red flashes. Stream audiences are large. Some viewers have photosensitive epilepsy. This is a Level A rule in the accessibility rules, which means it is the most basic level.

How to check: Run each alert animation through a flash analyzer tool.

Sleak does not have this yet.

### 5. Control alert audio

Give alert sounds and text to speech a volume and a mute for each type, in the dashboard. Never play overlay audio without a cap that the streamer set. Uncontrolled alert audio drowns out the streamer and the stream.

How to check: Each alert type that makes sound has a volume control and a mute.

Sleak does not have this yet.

## Part X. Artificial intelligence features

This part is about features where a model makes suggestions or takes actions for the user.

### 1. Say what the AI can do and how well

At the point of use, state what an AI feature can do and how reliable it is. Show uncertainty where it matters, instead of using a confident tone. People trust AI too much or too little unless their expectations are set. This comes from the Microsoft guidelines for human and AI interaction, guidelines one and two.

How to check: Each AI feature has a line about what it can do. Where outputs vary, it has a confidence cue or a way to verify.

Sleak does not have this yet.

### 2. Make AI easy to start, dismiss, and correct

Make an AI suggestion one action to accept and one action to dismiss. Make it easy to edit before it applies. Make applied AI changes undoable. AI is often wrong, so fixing or dismissing it must cost less than doing the task by hand. These are guidelines seven, eight, and nine of the same Microsoft set.

How to check: For each AI action, count the steps to dismiss and to undo. Each takes one step.

Sleak does not have this yet.

### 3. Do less when unsure

When the model is uncertain, offer options or ask a question. Do not act. Never take outward actions on a guess. Outward actions are things like send, post, and delete. Acting on a weak guess turns a wrong answer into damage. This is guideline ten.

How to check: Low confidence paths show choices, not an action that already ran.

Sleak does not have this yet.

### 4. Explain and label AI output

Mark AI generated content as AI generated. Give a short reason or source for what the AI did. People need to know why it did that, so they can judge whether to trust it. This is guideline eleven.

How to check: Every AI output carries a label and a reason or a source link.

Sleak does not have this yet.

### 5. Give global controls and announce changes

Give users global settings to limit or turn off AI behavior. Collect specific feedback on outputs. Tell users when AI behavior changes. People need control over a system that learns and changes. These are guidelines fifteen, seventeen, and eighteen.

How to check: Settings has an AI section with an off switch. Release notes inside the product flag changes in AI behavior.

Sleak does not have this yet.

## Part Y. Sound and touch feedback

This part is about sound, and about haptics. Haptics are small vibrations that a device uses to give feedback.

### 1. No autoplay audio without control

Never autoplay audio for longer than three seconds, unless a visible control can pause or stop it. A visible volume control that sets sound to zero, independent of the system volume, also works. Autoplay audio drowns out screen readers and startles people. This is a Level A accessibility rule.

How to check: Load each page with the sound on. Any audio over three seconds has a pause or volume control at the top of the page.

Sleak does not have this yet.

### 2. Sound is optional and never the only signal

Pair every sound with something people can see. Give sounds their own mute and volume setting. Tie each sound to one cause. Many people work with sound off, or cannot hear. A sound that carries the only signal gets lost.

How to check: Mute the app. Every event that plays a sound still shows a visible change.

Sleak does not have this yet.

### 3. Haptics need a consistent cause and effect

Use the same haptic pattern for the same kind of event everywhere. Match its strength and sharpness to the animation that goes with it. A haptic that does not support one clear cause and effect confuses people and feels pointless. This comes from the Apple design guidelines.

How to check: List the haptic calls by event type. Each event type has one pattern.

Sleak does not have this yet.

### 4. Use haptics sparingly and make them optional

Do not play haptics on frequent events, such as scroll ticks or keystrokes. Let people turn haptics off. Keep every flow fully usable without them. Frequent haptics become tiring. Some devices and some users have none at all.

How to check: A haptics setting exists. No haptic fires on each scroll item or each keystroke.

Sleak does not have this yet.
