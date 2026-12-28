# Face Mask 3

Open **Device Info → Face Mask 3** on a TrueDepth iPhone. Hold the phone
upright, keep your face centered and stay 18–25 cm from the front camera.
Move the cyan ring onto the single white target. Tap anywhere when the
guide turns green, then hold still until the bottom strip advances.

| Head target in the guide | Yaw | Pitch |
| --- | --- | --- |
| Up | 0° | 10° up |
| Closed | 0° | 10° up |
| Down | 0° | 15° down |
| Left | 32° left | 10° up |
| Right | 32° right | 10° up |

Look at the camera with both eyes open for **Up**. Keep the same pose
for **Closed**. Tap first, then gently close both eyes and hold until
the phone gives a haptic cue. Reopen your eyes for **Down**.

Each tap collects five distinct depth frames. The first burst checks
that both eyes are open. The second waits for both blink coefficients
to reach 0.5 for 250 ms and skips camera color for those five frames.
A gap in depth delivery, lost tracking or moving outside the allowed pose pauses
the count. The first burst also requires camera color. The 25 frames
stay in memory. The separate Face model capture library still uses
three poses and the original v1 file format.

## From scan to mask

After the last tap the camera image disappears. ARKit keeps tracking
the head while the squircle shows a 320 × 320 mirror of the growing
mesh. The app requests the lowest pixel rate available at or below
the capture resolution and frame rate. Some phones offer only one
format. The app reads head pose at most 15 times per second and stops
reading image and depth buffers.

The app aligns each burst internally, registers each new surface to
the first on the rigid upper face and applies those corrections to
the original frames. It caches the corrected measurements and emits
provisional meshes during fusion. The ring interpolates between
processing milestones. At 94% the fused surface is ready. Contours,
curve projection and each lens sweep report progress through 99%.
The handoff to the viewer completes the ring. A triangle appears when the sweep reaches
its nearest vertex by 3D distance to either eye. A white leading edge
fades into color. Only measured triangles participate, so gaps remain
visible.

The closed burst registers to the open face independently. It contributes
only inside a 25 mm diameter disc around each tracked eye. The central
15 mm uses measured lid depth minus 3 mm. A cubic smoothstep fades back to
the open surface by the outer edge. The patch is part of the same mesh
before triangulation and denoising. Missing open samples in the core can
use a measured lid triangle. A scan needs at least 15 of 29 depth samples
within 3 mm of each eye axis to estimate its center.

Each eye keeps its tracked X and Y. Its Z is the median central lid depth
minus the assumed 3 mm lid offset and 11 mm eye radius. These are modeling
assumptions. The line joining those corrected centers sets the horizontal
axis of the common lens plane. A difference in depth turns the plane
slightly about the vertical axis. The 10° downward tilt is applied around
the corrected eye line. The lens centers are separated by the 3D distance
between the eyes, with 12 mm of relief at both pupils.

Within 17 mm of each
eye center (12 mm eyeball radius plus 5 mm), color comes from one
shared chin-up exposure. The frame with the best coverage of the
less visible eye wins, with total coverage as the tiebreaker. Missing
color there falls back to shaded geometry. Elsewhere color blends
across the accepted views as before.

All live stages use the capture camera's horizontal orientation. The
ring tracks the current stage and the next action lights up when ready.

1. Tap **Next · Trace contours** to see the contours in the same live mirror. White
   sections extend through the eyes for one second. The ridge takes
   half a second, then the teal and purple outlines and lens guides
   take one second. Thin white contours on the face mark each millimeter
   of perpendicular distance to the shared lens plane, up to 30 mm behind
   it and 50 mm forward toward the phone.
   Every fifth line is heavier. Red marks 0 mm where the plane intersects the scan.
   Gray marks the 17 Pro Max screen outline and any scan intersection
   with its plane, 50 mm forward of the face-facing lens plane. The readout
   measures the detected tip against that plane along its normal.
   The green outlines include the full aesthetic refinement. Blue guides
   show the angular field and stereo overlap on this screen only.
2. Tap **Next · Fit mask**. The mesh appears over the scan while a background
   worker relaxes the quads, fits them to the surface and smooths them.
   The mirror shows translucent lenses and thin white quad edges throughout fitting.
   The automatic path uses 50% bridge cutout, 75% nose pads, 3 mm
   relaxation and 75% smoothing. Incomplete coverage offers a rescan.
3. Turn your head to inspect the result. Thin white lines outline the
   quads throughout fitting and on the finished mask. If tracking drops out, the
   mirror holds the last pose while fitting continues.
   The nose cover moves with the mask from the first relaxation frame.
   Each side fits along an oblique ray so the mesh can move toward or
   away from the scan. Smoothing also checks the gaps at edge midpoints
   and triangle centers. Below the tip, the cover extends downward
   without curling back under the nostrils.

   The cover starts at a single vertex on each cheek. Each column
   toward the ridge adds one vertex until it reaches seven. Each vertex
   connects to two in the next column, with a triangle between adjacent
   pairs. The columns curve forward from the mask and straighten toward
   the open lower edge. Two strips of quads finish each side at the
   centerline, which continues vertically from the measured tip.
4. Tap **Next · Build headset** to add the walls connecting the fitted
   mask to the lenses. The mask and walls switch to graphite gray for
   assembly and inspection. Turn your head to check the join in profile.
5. Tap **Inspect model** to stop the front camera and hide the scan.
   Choose **17 Pro Max** (default) or **17 Pro** to size the housing.
   Tap **Guides** to see the screen outlines, **Mask** to hide them and
   **Shell** to restore the housing. The fitted nose cover stays visible
   in every mode. The shell meets the lower edge of the nose cover.
   The display defaults to 50 mm from the lenses. Choose **Nose fit**
   to use the proposed spacing for the current scan. When that is
   already 50 mm, a single button appears.
   Drag to rotate the assembly, flick to let it coast and pinch to zoom.
   Touch again to brake.
6. Tap **View finish** to inspect the same model with matte graphite
   shading and clear lenses. Wireframes and diagnostic colors disappear.
   **Scan again** starts a fresh capture.
   Leaving the example stops the camera and cancels outstanding work.

The mask samples color within 3 mm of each red junction and halfway
between the inner and outer landmarks above and below each eye. Each
patch contributes one color. Averaging the lightness and chroma vectors
in Oklab handles hue wraparound and reduces the influence of outliers.
The tint stays fixed while the quads move. If no patch has color, the
mask uses neutral gray. Back-facing triangles on the scan and mask
are black. In the overlay the front of the mask stays visible during
fitting. Its back still tests against the scan depth, so the far temple
disappears behind the face as the wearer turns.

## Lens outline and clearance

Both eyes use a common plane perpendicular to the gaze, 10° down.
The estimated pupil is 11 mm ahead of the corrected eye center, with
another 12 mm to the lens. The pair spans up to 130 × 60 mm. At 66.1 mm
IPD that leaves 31.95 mm from each optical center to the temple edge.
A fourth-power superellipse bounds the outer halves. The inner halves
can extend to the centerline but never cross it.

The outlines screen slices the scan with planes parallel to the shared
face-facing lens plane at the fixed gaze. White lines mark the same
distances on either side, including beyond the lens outlines and across
the nose cutout. The red line shows where the scan crosses the infinite
plane. It can therefore appear even when the fitted lenses clear the face.
The lines disappear when mask fitting starts.

The animated green outline shows each fitted lens. A white circle marks
a nominal 4 mm pupil. A green plus marks the gaze intersection 12 mm
farther along the same axis. They separate in a turned view.

Face Mask 3 uses physical clearance in the lens plane. A brow that only
blocks an eye-to-lens sightline no longer changes the outline. Set
`MaskReview.ShowLensDiagnostics` to true to see the direct hits in red
and the 45° reference markers in green.

Each lens has 48 spline controls (7.5° apart) and 384 radial samples
(0.9375° apart). For each pair of adjacent samples, a sweep along the
sector bisector adds enough margin to cover both edges of the sector.
That hard limit protects the filled lens between samples. If a sector
limits the opening, the fitter also checks its radial edges without the
extra margin to find actual approaches to the 1 mm clearance threshold.

Each lens follows its own 1 mm clearance limit along the nose. To find the
brow, the fitter samples three vertical lines spaced 1 mm apart, centered
6 mm outward from the nasal limit. It targets 2.5 mm of clearance at
the inner brow and requires support from at least two lines. The hard
1 mm limit still applies everywhere.

When the scan does not reach that distance, the fitter looks for a turn
from the nose wall into the brow on the 7 mm section behind the lens
plane, then tries 8 mm and 6 mm. It uses the height near the outward end
of the turn. A rolling probe or the projected dip supplies the estimate
when no usable section turns toward the temple.

Each eye uses its own height estimate, clamped to 5–28 mm above its optical
center. Its nose wall turns through a quarter circle of up to 5 mm
radius. A cubic Bézier from the end of that turn
rises to the squircle at 45% of the distance from the optical center to
the temple. Its first handle is horizontal and its last handle follows
the tangent of the squircle.

If an eye lacks a nasal limit or a usable contour, the fitter can
still use a rolling probe. With four usable contacts it uses three cubic
Bézier segments. The first starts at the horizontal nose clearance limit. Its
tangent follows the measured nose wall over the preceding 7.5°. Both
handles at the join with the second segment follow the slope measured
by the 8 mm balls.

The initial join sits 1 mm above the inner end of the fitted brow line.
Three rays 0.9375° apart aim at and around that join. They first check
the 1 mm clearance directly in the lens plane. If needed, they try balls
of 2 to 7 mm diameter in 1 mm increments, each tangent to the lens on
the face side. The center stop projected onto the plane can extend the
join by up to 4 mm when both neighboring stops lie within 2 mm of it.
Without that support the initial join stays in place. These probes
ignore the same 16 mm eye region as the larger balls. The hard clearance
test still covers the full scan.

The crest lies 45% of the
way from the optical center to the temple and 80% of the way from the
starting height to the 30 mm ceiling. The last two segments meet horizontally.
The third rounds down to the vertical tangent at the temple. The lower
half keeps its original limits.

With fewer contacts or an unusable brow anchor, the guide starts
horizontally at the projected red nose dip and joins the original
squircle tangentially. Each eye supplies its own guide. A
missing dip or a dip outside the inner upper region leaves the measured
limits unchanged.

At each of the 384 samples the periodic cubic B-spline fits within the
tighter of the guide and the measured clearance limit. The guide does
not create direct hit markers. Each eye has independent spline controls
and clearance corrections. A blocked center suppresses that lens outline.

### Aesthetic refinement

The guided scan always uses the fully refined outlines. The second pass
starts with one mirrored master lens. Both eyes contribute their physical
limits in coordinates that run from the nose toward the temple. The lower
half can only trim inward. Above the eye, each side may gain up to 3 mm
where the newly covered sectors keep at least 2 mm of clearance from
the measured face in the lens plane.

The master starts as a rounded superellipse. The fitter identifies the
largest violation and tries supporting lines through that point. It
keeps the cut that costs the least sampled area and repeats until the
master fits. Smoothing reciprocal radii with a cosine window rounds the
corners inward. This lets a cheek contact shorten a broad arc without
copying a local dent to the other eye.

The last pass checks how much room each direction has in the opposite
eye. It transfers each point of the master to the other eye using the
same projection as the blue overlap guide. A point well inside the
opposite opening means this lens can limit the binocular view. The
preference for the independent fit rises smoothly from 4 mm outside to
4 mm inside that opening. It is strongest toward the nose and fades
to zero toward the temple.

A raised cosine window averages that preference over 45° to either side
so the transition spans the brow and cheek. Each of the 384 rays stays
between the measured and designer radii. The temples share a silhouette
while the bridge can be asymmetric.

The lower rim follows each fitted nose wall down to a rounded corner.
A line rising toward the temple sets the lower edge. Its slope ranges
from 1 in 5 to 1 in 20 as stereo priority increases, retaining more of
the downward view in directions both eyes use. The corner rounds inward
over a 2 mm transition and stays inside the original fit. The adjustment
fades as the fitted depth below the pupil drops from 30 to 26 mm.
It also fades toward the shared temple arc.

### Angular overlap

On **Face contours**, the heavy blue line encloses directions available
through both apertures. The pupil starts 11 mm along the gaze direction
from the eye center corrected by the closed-eye burst. The lens fit, pupil
marker and blue guides use this same point. The guide projects each pupil
onto the common lens plane along the gaze direction. For each of 384 directions in
the lens plane, the fitter intersects a ray from each projected pupil
with the segments of its final lens outline. It divides the two distances
by the respective pupil-to-plane distances and keeps the smaller slope.
The aligned plane makes the two pupil distances equal, so both blue
boundaries have the same size in lens coordinates. Perspective can
still change their apparent size when the head turns.
A temporal ray in one eye corresponds to a nasal ray in the other.

A blue dot marks 0° on the gaze axis. Thin blue rings start at 5° and advance in 5° steps.
Their radius is the pupil-to-plane distance times the tangent of that
angle. Each lens clips its own rings. The guides describe geometric
aperture only. They omit Fresnel refraction, eye movement, and display
size and placement.

This models a flat lens against the available scan. Missing depth,
measurement error, movement, lens thickness and the mounting rim can all
affect real clearance. The outline is a design preview, not a cut file
or a validated optical field of view.

## Lens solids

The live flow fits the pair with a gaze of 10° down,
12 mm pupil relief, 15% nose stiffness and 200% brow stiffness. The
transparent solids extend 2 mm forward. If clearance is insufficient,
the viewer offers **Scan again**.

On the reconstruction worker, a shared 1 mm grid stores distances to
skin triangles out to 5 mm. A clearance query can skip an exact 4 mm
search only when the nearest grid sample still clears that radius
after subtracting the distance to the sample. Near the scan the same
triangle tests apply. Each surface row groups nearby triangles into
runs of 16 with a bounding box so whole runs can be skipped.

The base bending penalty falls to zero within 15° of the projected
nose dip and returns to the local weight between 15° and 30°. The
rounded corner phases in a minimum of 10% of the brow penalty approaching
the brow curve. The clearance limits apply at every stiffness.

### Optional lens diagnostics

The normal **Headset assembly** view shows the face, fitted mask and glass.
Set `MaskReview.ShowLensDiagnostics` to true to see the overlays described
below. The larger distance grid, offset sections and wall contacts are
computed on first use and cached. They do not affect the fitted outlines.

The filled red dot marks the nose dip on the scan. The red ring is its
orthogonal projection onto the shared back plane, even when that point
lies between the two lenses. A fine line connects them. Both stay visible
as the preview tilts. On a shallow bridge the dip uses the same measured
ridge sample nearest the eye midpoint as the mask anchors.

When the dip is less than **6 mm** from the shared lens plane, a gold
ball **8 mm in diameter** rolls from each optical center toward the red
ring. Its center stays 4 mm toward the face so the ball touches the plane.
The plane extends beyond the current outline to let the ball explore the
bridge before the rim is shaped. Each step slides along the scanned
triangles, ignoring skin within 16 mm of either eye center. Mint dots
mark the resting contacts on the scan within 0.03 mm. The ball can
settle against one surface, wedge between two, or reach its target
without touching skin.

From the optical center, a fan of 8 mm balls sweeps toward the temple
in **3.75°** steps. The first shot aims at the highest rolling contact,
or the direct red hit nearest the dip if there is no rolling contact.
Each shot stops at the first face contact. The sweep ends on the first
miss within the original lens envelope. The same 16 mm eye exclusion
applies. Contact points project orthogonally onto the lens plane.

The innermost projected contact starts the outward run. With at least
five samples the fit skips the last one, or the last two with seven or
more. It uses up to eight of the remaining contacts nearest the nose.
Blue dots and a blue line show the samples and least-squares direction.
Gray dots show excluded shots. Fewer than three samples, less than
3 mm of outward travel or less than 1 mm horizontal standard deviation
suppresses the blue line. A three-point line is diagnostic only.
The measured 1 mm clearance limits still apply.

With lens diagnostics enabled, small red dots with white borders show direct
ray hits on the lens plane where the clearance to the scanned face
reaches 1 mm. They stay at the measured locations even if the fitted
lens pulls farther inward. Only spaced samples are drawn so dense hits
stay distinct.

White lines on the face-facing lens plane trace gaps of **3, 6, 9 and
12 mm**, from thickest to thinnest. Each line is a section of the
corresponding outward offset of the scanned face. The viewer samples the
shortest 3D distance to measured skin triangles on a 1 mm grid shared by
both eyes. It interpolates those distances over subdivisions of the fitted
lens triangles, so lines end at the lens boundary. A level that misses
the lens produces no line. The gaps are estimates and do not change the
fit.

With `ShowLensDiagnostics` enabled, the preview also shows the closest
points **on the scan** for
the 384 rim samples per lens. Each sample checks the 2 mm wall from back
to front every 0.25 mm. Orange marks a gap of 1 mm or less, with the
fitter's 0.02 mm tolerance. Larger gaps grade from yellow to green up to
5 mm. A single contact appears as a dot. Adjacent contacts form a line,
with breaks at missing samples and jumps over 1.5 mm.
A red diagnostic hit can have a larger gap after smoothing.

### Connecting the mask to the lenses

The assembly and inspection screens show a loft of five strips per eye.
Each edge on the fitted opening maps to one edge on the lens. Starting
from the gaze sections, the fitter selects ordered samples of the final
rim to favor right angles and similar widths at both ends of each quad.
The glass uses those same vertices in the assembly. The contour and
fitting screens retain the full 384 samples per lens.

The assembly starts with five equal steps along each straight line from
the eye opening to its matching lens sample. The first step forms a
transition strip. The other four rows span the remaining distance.

At each opening vertex the fitter measures the angle between the ray
into the adjacent mask band and the ray to the lens. A flat continuation
measures 180°. At 120° or above the first step stays straight. At 60°
or below it extends 2 mm along the fitted mask normal. In between, a
cubic smoothstep blends both its length and its direction.

After the first skin clearance pass, the fitter measures the approach
of the last strip in a section perpendicular to the lens rim. One ray
runs forward along the seat toward the display. The other points from
the rim to the previous row. A straight approach from the eye
side measures 180°. Where the loft doubles back from the brow or nose
(90° or less), its last strip extends the rim outward by 1 mm in the lens
plane. This adjustment fades to zero at 120° using the same smoothstep.
The three middle strips remain free to move.

**Headset assembly** and **Inspect model** show the original extrusion
weights on the mask edge and both end strips. White means no extrusion,
light blue means partial extrusion and blue means full extrusion. The colors
describe the bend before each adjustment. Turn your head in assembly
or drag the model in inspection to see behind the nearer walls.

The mask opening and lens rim stay fixed. Tangential relaxation and
smoothing move the free rings, with less motion on either end strip as
its extrusion weight increases. Before and after smoothing, the fitter
lifts vertices away from the scan. The clearance target uses the smallest
of the following distances, with a 1 mm floor.

- Distance to the fitted mask opening
- 1 mm plus half the distance to the lens rim
- 5 mm

On both end strips the target blends toward 1 mm at full extrusion.
Clearance corrections may move an extruded vertex off its initial target.
Starting at the far edge of the strip, the fitter also checks the return
triangles against the fitted mask and pushes free corners away from
nearby mask triangles to target a 1 mm gap. The shared edge itself
has zero separation by design. Both meshes share positions and normals
there. The live mirror omits the seat and retaining lip. These checks
do not certify printable wall thickness.

### Housing and screen guides

The inspection view centers the usable landscape display on the shared
optical axis. The guides follow the lens plane's tilt. The default screen position
is 50 mm from the face-facing lens plane, leaving 48 mm beyond the 2 mm lenses. Orange marks the outer
perimeter. Yellow marks the two openings, inset 3 mm along the inward
normal with a 2 mm divider. The screen guide runs straight across the top
and bottom. Each opening curves into the divider with matching 29 mm fillets.

| Screen | Display pixels | Usable landscape size |
| --- | --- | --- |
| [iPhone 17 Pro Max](https://support.apple.com/en-us/125091) | 2868 × 1320 | 148.1 × 72.9 mm |
| [iPhone 17 Pro](https://support.apple.com/en-us/125090) | 2622 × 1206 | 134.5 × 66.6 mm |

Both presets use 460 pixels per inch. The long dimension excludes one
[62-point top safe inset](https://qiita.com/MJeeeey/items/a640922da33dacc0fc30)
at 3× scale for the camera end. This estimates the usable screen rectangle.
The phone body and case can extend past the guide.

In the final inspection view the contact edge rolls away from the face
along a 6 × 3 mm ellipse. The arc continues past the quarter turn until
it meets the outer wall at a single sharp edge. The roll gradually flattens under the cheeks.
A recessed line separates the cover from the viewing box. It curves gently
across the crown and sweeps back 28 mm at the temples. The center
of the crown rises 3 mm and moves 4 mm forward to clear the forehead. From phone to face
the 2 mm bevel steps inward at 120°. The bevel and the rim crease
fade into a smooth panel beneath the nose. Each column starts on the
lower edge of the fitted patch and follows a cubic curve to the display.
Matching the horizontal positions of these columns in the lens plane
keeps the panel aligned with an off-center nose.

Assembly and inspection reserve 1 mm in front of the fitted nose cover.
The suggested distance uses the largest projection of the fitted
cover along the lens normal, including its continuation below the tip.
Add 1 mm and round up to a multiple of 5 mm. This can shorten or
lengthen the housing. The estimate describes mechanical clearance only.
Changing the spacing does not simulate focus or select a Fresnel lens.

The preview flattens any excess beyond the selected distance minus 1 mm
and marks it in red. A label reports how much more space the nose needs.
Use **Mask** to see the affected area behind the divider.
Each change starts from the original fitted cover, so increasing the
distance restores the tip. Compare the synthetic 53 mm projection in
`MaskShellLimit.png`, `MaskTipLimit.png` and `MaskNoseFit.png`.

Each lens seat follows the fitted rim forward 2 mm. The retaining lip turns
inward 0.5 mm near the skin and up to 2 mm elsewhere. The two viewing
channels connect the lips to the rounded openings on the phone plane.
They narrow around samples of the nose cover. The flat frame joins
both openings to the outer wall and includes the central divider.

The housing shares vertices along the joins. Each directed edge must
have a reverse edge, and the closed surface with two through openings
must have Euler characteristic −2. The synthetic tests check the frame
orientation and triangle crossings on both phone sizes. See
`MaskShell2868.png`, `MaskShell2622.png` and `HeadsetFinishedTurn.png`
in the test output. `PrivateShellReplay` runs geometry checks locally when
`XUI_PRIVATE_FACE_MODEL` points to a saved scan. Physical wall thickness
and printability still need validation before STL export.

### Shaped loft reference

The component tests still build the previous version separately.
The rounded join starts up to 2.5 mm inside the mask, reduced to 1 mm
around the nose pad and shortened where the band is narrow. On longer
spans the cubic can run up to 3 mm farther toward the lens to spread
the turn across the brow.
The original fitted mask remains available for the preceding screen.

Six spans run from the rounded join to the seat. From the brow around
the temple to the cheek, each section follows a plane through the
10° downward gaze ray. Near the nose, the match shifts toward the nearest
rim point within 15° of the radial match, retaining the order around the
opening. Each fitted edge gets at least three lens samples.

For each sample the target
skin clearance in millimeters is `min(5, distanceToPurple, 1 + distanceToGreen / 2)`.
Distances to the boundaries use the nearest segments. The interior rows
relax after the initial skin offset, carrying the lift into neighboring
rows. The fitter then checks clearance against the scanned triangles again.
A return over the contact
band starts with at least 1 mm of lift. Keeping samples in order along
each span takes priority over exact clearance on short turns.

The rounded join leaves the mask with matching normals and its last
handle follows the direction of the first loft span. The white grid
shows the polygon boundaries in the buildup and inspection views.
Internal triangulation edges stay hidden where the sample count changes.

The seat follows every rim sample forward 2 mm. Its inward lip blends
from 0.5 mm at tight contacts to 2 mm where the scan leaves room.
The loft, wall and lip have separate normals at their shared edges.
The wall shades smoothly around the perimeter and the lip stays flat.
This older test fixture ends at the lip.

The back of the lens occupies the fitted plane. The front is 2 mm farther
along the shared gaze normal. The two caps and perimeter form a closed solid.
The translucent pass tests the opaque depth buffer and blends each covered
pixel once, with a stronger tint on the perimeter. The extrusion has not
been checked for mechanical fit or collisions.

## Detailed editor in component tests

The component tests retain the detailed editor to inspect intermediate
geometry independently of the guided phone flow.

Thin light gray lines trace three sections through the measured mesh.
One runs around the head at the average eye height. The other two run
vertically through the eyes. The fourth gray line follows the existing
asymmetric nose ridge. Missing triangles leave gaps in the sections.

Labels use the wearer's left and right, so **L** appears on the right in
the front view. The center row follows the section around the temples.

| Landmark | Left inner / outer | Right inner / outer |
| --- | --- | --- |
| Top | LTI / LTO | RTI / RTO |
| Center | LCI / LCO | RCI / RCO |
| Bottom | LBI / LBO | RBI / RBO |

**NI** and **NO** mark the inner and outer nose anchors. Each oval has
seven landmarks. A single span connects each cheek to its nose anchor.
At 2× zoom, **NIL** and **NIR** identify the wearer's left and right inner
nose handles. Other handles use the anchor name and a number. Labels
move to avoid nearby points and text as the face rotates.

- Blue points mark the brow, forehead and cheeks. Each green temple point
  starts at the first outward crossing of the eye-height section at a
  straight-line distance of 35 mm (inner) or 55 mm (outer) from its eye.
  Each pair then shares its mean Z. The mesh supplies X independently on
  each side at that depth, so final distances can differ on asymmetric faces.
- Temple handles point straight up and down along Y. Each extends
  two-thirds of the vertical gap to its brow or cheek.
- The inner cheeks share a horizontal section 25 mm below eye height and
  the outer cheeks share one 45 mm below. A pair can move together by up
  to 3 mm to find coverage. Each cheek's handles share the tangent fitted
  to its section within 4 mm either side of the anchor. The outward handle
  covers two-thirds of the X gap to the temple. The inward handle measures
  two-fifths of the 3D distance between the two cheeks on that oval.
- **RTI** and **LTI** share a horizontal plane 25 mm above eye height.
  At each anchor both handles lie along the intersection of this plane
  and the face tangent plane, using the interpolated mesh normal.
  **RTI1** and **LTI1** each measure one-third of the distance between
  the two anchors. **RTI2** and **LTI2** extend
  along their tangents by half the distance to the corresponding
  inner temple (**RCI** or **LCI**) projected onto the horizontal XZ plane.
- **RTO** and **LTO** share the average height of their two independent
  hits near 60 mm above eye height. Each has its own section plane,
  perpendicular to the line from that anchor to its inner brow. Both
  handles follow the tangent where the plane cuts the face. The inward
  length is one-quarter of the distance between **RTO** and **LTO**.
  The outward length is half the distance to the matching outer temple
  (**RCO** or **LCO**) projected into XZ.
- Follow the measured ridge from the dip toward the tip for 5 mm to **NI**.
  Continue to **NO** by the vertical gap between cheek rows plus 5 mm.
  At the usual heights this puts **NO** 25 mm past **NI**. If the ridge
  ends before an anchor, leave that anchor unplaced.
  When there is no distinct dip, the ridge nearest the eye midpoint
  supplies the root. A gap elsewhere on the ridge does not discard an
  anchor that has its own measured support.
- The teal outer oval surrounds two eye openings. Thick gray highlights
  the original inner oval across **RTI–LTI** and **RJ–NI–LJ**.
  The pink curves around the temples and cheeks belong to both layouts.
- **RJ** and **LJ** mark the junctions at Bézier parameter 2/3 from each
  inner cheek toward **NI**. Each eye loop follows the original oval from
  its junction through the cheek and temple to the brow. The purple return
  curve reuses the inward brow handle. At the junction, reflect the
  retained cheek segment's last de Casteljau handle across the junction.
  This matches direction and speed between the cheek segment and the
  new link when both run from 0 to 1. The original oval stays intact.
- Red shows an alternative cutout between the brows and the junctions.
  One-third of the way from **NI** to the ridge at inner brow height,
  offset 3 mm to either side along X for **RX** and **LX**. Their upper
  handles extend 6 mm toward the brow and their lower handles extend
  3 mm toward the nose, parallel to the slope of that line.
- Green outlines possible nose pads. Start at **RJ** or **LJ** on the
  red curve's tangent. The short S bends into the pad and a longer
  return rejoins the pink curve at **RBI** or **LBI**. The two
  handles at the pad share a tangent but have different lengths.
  Split the original cubic at one third of its parameter range. The
  tangent there is the normal of the pad construction plane. Intersect
  a circle of radius 10 mm in that plane with the measured face and
  choose the hit most closely aligned with the corresponding eye.
  A thin white line connects the split point to **RNP** or **LNP**.
  The white eye circles show the assumed 24 mm diameter. If a side has
  no valid eye-facing hit, its curve stays purple. Zoom to 2× for
  guide names and 3× for handles.
- Small dots show the Bézier handles. Each matches its anchor color and
  connects to it with a thin gray line. The yellow handles extend sideways
  at the ridge anchor's height and depth. Each **NI** handle measures
  one-sixth of the **RBI**–**LBI** span. Each **NO** handle measures
  one-fifth of the **RBO**–**LBO** span. If one cheek is missing, the remaining
  side uses the horizontal span between the eye columns. Pinch to inspect
  the handles. The scan does not measure tissue stiffness or pressure.

## Mask curves

Tap **Next** to see only the outer oval, both eye openings and the white
eye outlines on the scan. Bridge cutout starts at 50% and nose pads
at 75%. The bridge slider blends the purple brow return toward red.
The pad slider blends the junction-to-cheek section toward green,
leaving the rest unchanged.
Each original cubic is split to match the guide's two spans. Blending
their corresponding handles keeps the joins tangent throughout the range.
At 0% the purple shape is unchanged. At 100% the opening follows the guide.
The pad vertex travels linearly along the white segment, so 50% means
5 mm of travel in 3D.

The yellow ridge joins the centers of the outer and inner forehead
curves with a straight segment. A cubic Bézier connects the inner
forehead to **NI**, then a straight segment continues to **NO**.
The two handles follow those straight segments and each measures
a quarter of the distance from the inner forehead to **NI**.
The scan controls visibility during rotation. The free curve keeps
its shape through the depression between the eyes.

Tap **Next** to see the bands as thin colored lines without outlines
or point markers. Two pairs of red branches meet the yellow ridge. The upper pair
connects to the purple brow curves and the lower pair to the nose pad
curves. Each search considers both eyes together. It favors short
connections whose chords already approach the desired angles.
At each junction the two red tangents and the yellow tangent toward
the green rim are 120° apart. The red curves meet the sampled purple
outlines at right angles. These angles are measured in head space
and can look different when projected onto the screen. The gray
oval connections remain on the landmark screen.

Five bands run around each temple. The two bands next to each eye
turn down the bridge. The other three continue around the outer rim.
From brow to temple to cheek, each row divides the straight segment
between matching arc-length samples of the purple and green outlines
into fifths.

At each end of that sweep, a cubic takes the two-fifths divider to
the red junction. Its handle at the junction blends the unit tangents
of the purple eye opening and the green outer rim where the red arm
and the yellow stem meet them. Both tangents point toward the same
side of the face. The direction is 60% purple and 40% green, normalized
after blending. The other handle uses the same blend at the brow or
cheek. Each handle reaches one third of the divider's endpoint distance.

The two outer dividers split the remaining distance to the rim into
thirds. The inner divider follows the midpoint between the eye opening
and the two-fifths divider, passing through the midpoint of each red
arm. The small offset from the straight midpoint tapers to zero at
the cheek and brow. Along the bridge the inner divider runs between
the eye opening and the yellow ridge. The bands follow the current
cutout and nose pad settings. The preview and the raw mesh share
the same rows, including a row through each pad apex.

Tap **Next** again to inspect the mask by itself. The 372 quads follow
the five bands on each side. The three outer bands meet across the
forehead and nose. Two bands per eye continue down the yellow ridge,
sharing vertices with the opposite side along the centerline. The
forehead and nose junctions each have six edges. The outer rim and
the two eye openings remain open.

Drag to rotate and pinch to zoom. **Back to bands** shows the curves
at the same angle and zoom. **Edit curves** returns to the slider
settings. When the side anchors are available but the nose
anchors are missing, **Next** skips trimming and shows the two open
temple strips.

## Refine the mesh

Use **Next** from the raw mesh to start refinement. All four views
share the same 372 quads. The back buttons preserve rotation,
zoom and slider values.

1. **Relax quads** starts at 3 mm. The slider sets a travel limit from
   0 to 20 mm in 0.1 mm steps. Each of 80 passes fits a square to each
   quad. Its error E is the sum of squared corner offsets divided by the
   sum of squared distances to the centroid. Minimizing E + 5E² gives
   small quads a say in how their shared corners move and penalizes
   severe distortion. Interior vertices move in their tangent planes.

   Vertices slide along the green rim and purple eye openings, including
   the bridge trim and nose pads. The solver samples the change of
   direction over a 4 mm window every 0.25 mm along each curve. It gives
   a tight bend up to seven times the weight of an equal length of
   straight outline when balancing neighboring gaps. This redistributes
   the existing vertices. The four temple anchors stay fixed at eye
   height and each temple row stays on its straight segment.
   The travel limit uses physical arc length from the original position.
   Neighbors retain at least a quarter of their original spacing and keep their order.
   The readout shows the largest straight-line shift from the raw mesh
   across all vertices and separately for the boundary vertices.
2. **Face fit** searches for the closest measured triangle within 5 mm
   of each relaxed vertex. Each step balances attraction to that point
   with the motion of neighboring vertices and the original edge lengths.
   The fit can move a vertex at most 3 mm from its relaxed position.
   Edges and diagonals can change length by up to 12%. The screen reports
   how many vertices land within 0.5 mm of the scan. A larger gap can
   remain where following the scan would distort the mesh.
3. **Mesh smooth** keeps the fitted outlines fixed. Five passes move
   interior vertices toward their neighbors along the tangent plane,
   using nearby scan samples within 0.35 mm. The same travel and length
   limits apply throughout smoothing. The initial setting is 75%.
4. **Preview on face** shows the shaded mask with white quad edges on
   the color scan. Drag or pinch to inspect the fit. **Edit smoothing**
   returns to the last slider setting. **Full overlay** keeps the front
   of the mask visible over the scan. **Show clipping** also depth-tests
   the front against the scan so buried parts disappear.
   Neither view changes the mesh.

## Verification

Run the component tests with `--filter FullyQualifiedName~FaceMaskTest`.
Inspect `MaskUp.png`, `MaskDown.png`, `MaskLeft.png` and `MaskRight.png`
for pose guidance. The synthetic four-pose test gives each exposure
a distinct eye color to check for mixing. It renders `MaskDigitizeEyes.png`,
`MaskDigitize.png`, `MaskMirror.png`, `MaskCaptured.png`, `MaskSections.png`,
`MaskBridgeTrace.png`, `MaskRimTrace.png`, `MaskContoursReady.png`,
`MaskLensFront.png`, `MaskRelaxing.png`, `MaskFitting.png`, `MaskFinished.png`,
`MaskFinishedTurn.png`, `MaskOpticsFront.png` and `MaskOpticsTurn.png`.
`MaskInspection.png`, `MaskInspectionBack.png` and `MaskInspectionZoom.png`
show the isolated model before and after a drag, release and pinch.
The last view keeps the viewer and **Scan again** footer.
Separate geometry tests check gaze and stiffness variations as well as
agreement with the full clearance search.
`MaskLensComb.png` shows the independent fits above the refined pair.
Yellow teeth point inward on concave arcs and outward on convex arcs.
Their length scales with curvature up to a display cap of 10 mm.
Enable `MaskReview.ShowLensDiagnostics` for the same comb on the outlines.
`MaskBrowJoin.png` isolates independent brow turns and two synthetic
nose walls whose offsets differ by 4 mm. `MaskLensComparison.png` overlays
the original rims in orange and refined rims in green. `MaskLensSlope.png`
shows the same comparison with two asymmetric sloping nose cuts.
The tests integrate the geometric stereo opening over a 60° sector
centered on straight down as well as over the full rim. The loft tests check one-to-one
rim sampling, transition direction and width, column order, seam continuity,
skin clearance and triangle crossings. The
shaped reference also checks the mask seams and seat dimensions.
`MaskLoftBrow.png` and `MaskLoftWire.png` show the same oblique close-up
without and with the loft grid, respectively. `MaskLoftInside.png` shows the reverse side.
The tests also exercise the distance boundaries,
routed taps, interrupted bursts,
registration of a synthetic asymmetric face, landmark placement, cheek
and brow tangents, vertical temple handles, eye loop closure and tangents,
free cubic geometry, gaps in the projected outline, perpendicular pad
guides, slider travel, shared temple rows, rotation and zoom. At sixteen
slider combinations check the two poles, winding, three boundary loops,
yellow ridge, both red junctions and all four attachments.
The refinement test runs four bridge and pad combinations at 0, 3, 6
and 20 mm of relaxation. It checks that all three boundaries slide on
their original curves in order, vertices move around the pads and cutout,
and both temple rows remain straight at eye height. On the synthetic face
the tightest eye bends must have shorter edges than the straightest runs,
and the edges must stay within 0.4 mm of the sampled eye curves at the
default trim and pad settings. The suite checks every vertex, edge and diagonal after
fitting and at 75% and 100% smoothing, including on the optional local
replay. A single spike fails the test even if average stretch is low.
Inspect `MaskOnFace.png`, `MaskOnFaceNose.png`, `MaskOnFaceClipped.png`,
`MaskRelax.png`, `MaskRelaxMax.png`, `MaskRelaxNose.png`,
`MaskFit.png`, `MaskFitNose.png`, `MaskSmooth.png`,
`MaskQuads.png`, `MaskQuadsSide.png` and `MaskQuadsNose.png`
alongside `MaskOutlines.png`, `MaskOutlinesSide.png`, `MaskPadTrail.png` and
`MaskOutlinesNose.png` among the synthetic
`Mask*.png` and `Mask*.svg` files in the test output folder.
The optional local replay reads `XUI_PRIVATE_FACE_MODEL`
without writing any scan data. Live pose direction and tracking stability
still require a physical TrueDepth session.
