#ifndef KATARUNE_ROOM_INLAYS_INCLUDED
#define KATARUNE_ROOM_INLAYS_INCLUDED

// Detail is dimensioned in room metres, never in pixels or packed UV charts.
// Keep thin strokes antialiased and fade them before they become single pixels.
float RoomStroke(float d, float halfWidth, float aa)
{
    aa = max(aa, .00001);
    // Integrate the two edges over the pixel. A subpixel thread must not
    // deposit an opaque dot when its two analytic edges overlap.
    float edge = saturate((halfWidth + aa - abs(d)) / (2 * aa));
    return min(edge, halfWidth / aa);
}

// The same five petals as the prints, curtain ties and rug.
float2 Daisy(float2 q, float aa)
{
    q.x = abs(q.x);
    float petals = min(length(q - float2(0, .55)),
                   min(length(q - float2(.523, .170)), length(q - float2(.323, -.445))));
    return 1 - smoothstep(float2(.36, .245) - aa, float2(.36, .245) + aa,
                          float2(petals, length(q)));
}

float3 PrintedPaper(float3 c, float3 p)
{
    // Restrict the repeat to the plaster faces. Skirting, frame and
    // wainscot relief are separate planes in the same baked mesh.
    float face = min(abs(abs(p.x) - 2.23), min(abs(p.z - 1.88), abs(p.z + 1.913)));
    float plaster = (1 - smoothstep(.001, .004, face)) * smoothstep(.824, .848, p.y);
    float across = abs(p.x) > 2.225 ? sign(p.x) * (2.23 + 1.88 - p.z) : p.x;
    float2 wall = float2(across, p.y - .85);
    float px = max(fwidth(wall.x), fwidth(wall.y));
    float2 grid = wall / float2(.196, .146);
    float row = floor(grid.y);
    grid.x += frac(row * .5);
    float2 motif = (frac(grid) - .5) * float2(.196, .146);
    float aa = .60 * px;
    float2 petals = Daisy(motif / .0175, aa / .0175);
    float2 sprig = float2(abs(motif.x), motif.y) - float2(.020, -.009);
    sprig.y += .39 * sprig.x;
    float leaf = RoomStroke(length(sprig * float2(.45, 1)), .004, aa);
    float pin = RoomStroke(abs(motif.x) - .049, .00085, aa);
    float band = RoomStroke(wall.y - .027, .0016, aa) + RoomStroke(wall.y - .035, .0008, aa);
    float visibility = 1 - smoothstep(.004, .012, px);
    float3 print = c * (1 - .043 * pin * visibility);
    print = lerp(print, float3(1, .93, .84), .51 * petals.x);
    print = lerp(print, float3(.905, .665, .373), .58 * petals.y);
    print = lerp(print, float3(.455, .677, .547), .20 * leaf);
    print *= 1 - band * float3(.08, .14, .16);
    return lerp(c, print, plaster * (1 - smoothstep(.010, .025, px)));
}

float3 QuiltedCotton(float3 c, float3 p)
{
    // Unroll the front and sides of the duvet so the stitching continues
    // down the hanging edges rather than stretching at the bend.
    float2 uv = p.xz + float2(.0107, 0);
    float drop = max(0, .368 - p.y);
    uv.x += sign(uv.x) * smoothstep(.48, .63, abs(uv.x)) * drop;
    uv.y -= smoothstep(.64, .76, -uv.y) * drop;
    float2 diagonal = float2(uv.x + uv.y, uv.x - uv.y);
    // Measure before the repeat: derivatives of frac jump at each seam.
    float2 footprint = max(.00001, fwidth(diagonal) * .7071);
    float px = max(footprint.x, footprint.y);
    float2 cell = frac(diagonal / .202 + .5) - .5;
    float2 distanceToSeam = abs(cell) * .143;
    float d = min(distanceToSeam.x, distanceToSeam.y);
    float seam = max(RoomStroke(distanceToSeam.x, .0010, .65 * footprint.x),
                     RoomStroke(distanceToSeam.y, .0010, .65 * footprint.y));
    float piping = RoomStroke(d - .0035, .0015, .70 * px);
    float relief = smoothstep(0, .026, d);
    float2 bloom = Daisy(cell * 9, px * 5.15 / .143);
    bloom *= 1 - smoothstep(.0045, .011, px);
    // Warm cream throw and tassels keep their original painted border.
    float rose = smoothstep(.11, .19, c.r - c.g) * smoothstep(-.027, .011, c.b - c.g);
    float3 quilt = c * (.951 + .067 * relief);
    quilt *= 1 + (.041 * piping - .105 * seam) * (1 - smoothstep(.003, .008, px));
    quilt = lerp(quilt, float3(.98, .803, .73), .48 * bloom.x);
    quilt = lerp(quilt, float3(.93, .55, .24), .61 * bloom.y);
    return lerp(c, quilt, rose * (1 - smoothstep(.012, .032, px)));
}

// The glass reflects a graphic strip of the sky. Keep the bright stripes
// attached to the pane so that orbiting does not create shimmering noise.
float3 MirrorGlass(float3 c, float3 p, float3 eye)
{
    p.y += .162;
    float2 q = float2(p.x, max(0, p.y - 1.611));
    float d = length(q);
    float inset = smoothstep(.195, .200, p.y) * (1 - smoothstep(.249, .253, d));
    float stripe = p.y - .54 * q.x + .11 * eye.x;
    float gleam = RoomStroke(stripe - 1.17, .031, .003) + RoomStroke(stripe - 1.27, .010, .002);
    float3 sky = lerp(float3(.838, .891, .888), float3(.607, .775, .857), smoothstep(.35, 1.92, p.y));
    sky += gleam * float3(.169, .131, .119);
    sky *= 1 - .123 * smoothstep(.240, .243, d);
    return lerp(c, sky, inset);
}

// Fine brass inlay around the twin cupboard panels. The knot at the
// corners echoes the petal detail but leaves the main fields empty.
float3 Wardrobe(float3 c, float3 p)
{
    float2 q = abs(float2(abs(p.x) - .339, p.y - 1.386));
    float2 d = q - float2(.237, .583);
    float box = min(max(d.x, d.y), 0) + length(max(0, d)) - .017;
    float px = max(fwidth(p.x), fwidth(p.y));
    float linework = RoomStroke(box, .0016, px * .57);
    float2 knot = Daisy(d / .027, px * .55 / .027);
    float panel = (1 - smoothstep(.0005, .0015, abs(p.z - .24775)));
    float3 paint = lerp(c, float3(.943, .811, .698), .17);
    paint = lerp(paint, float3(.717, .407, .329), .48 * linework);
    paint = lerp(paint, float3(1, .943, .832), .74 * knot.x);
    paint = lerp(paint, float3(.894, .604, .326), .87 * knot.y);
    return lerp(c, paint, panel * (1 - smoothstep(.008, .018, px)));
}

float3 Maple(float3 c, float3 p)
{
    // Broad alternating grain follows the planks.
    float z = (p.z + .010) / .180;
    float course = floor(z + .5);
    float wave = 2.3 * p.x + 9.4 * course;
    float grain = 32 * z + 2.1 * sin(wave) + .9 * sin(4.6 * wave + 5 * z);
    float weight = 1 - smoothstep(.50, 2.7, fwidth(grain));
    return c * (1 + weight * (.009 * sin(grain) + .006 * sin(grain * 1.72)));
}

float3 RugBinding(float3 c, float3 p)
{
    float2 offset = p.xz;
    float radius = length(offset);
    float px = fwidth(radius);
    float piping = RoomStroke(abs(radius - .526) - .007, .0015, .62 * px);
    float reveal = 1 - smoothstep(.004, .012, px);
    return c * (1 - piping * reveal * float3(.11, .21, .18));
}

#endif
