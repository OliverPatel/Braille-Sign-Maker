include <sound_data.scad>;

// Layout (mm)
bump_length = 100;   // length of the strip the bumps are spread along (X)
block_width = 2;    // width of the block (Y) - each bump spans all of it
base_height = 2;     // thickness of the flat cuboid base
end_padding = 10;    // flat space at the left and right ends

// Bump dimensions (mm)
min_height = 0.5;    // Shortest bump above the base surfaceba
max_height = 1;    // Tallest bump above the base surface

// Auto-calculated sizes
total_length = bump_length + (2 * end_padding);
step_x = bump_length / (len(sound_wave) - 1);   // spacing between bumps
bump_width = min(2.5, step_x * 0.8);            // width of each bump along X (keeps a gap between bumps)

// Helper function to map audio (-1.0 to 1.0) to bump height
function get_height(val) = min_height + ((val + 1) / 2) * (max_height - min_height);

// One bump: half-ellipse profile extruded across the full block width
module bump(h) {
    translate([0, block_width, base_height - 0.01])
        rotate([90, 0, 0])
            linear_extrude(height = block_width)
                polygon(concat(
                    [for (a = [0 : 15 : 180]) [(bump_width / 2) * cos(a), (h + 0.01) * sin(a)]]
                ));
}

union() {
    // Flat solid base block
    cube([total_length, block_width, base_height]);

    // One bump per sample, running across the whole width of the block
    for (i = [0 : len(sound_wave) - 1]) {
        translate([end_padding + (i * step_x), 0, 0])
            bump(get_height(sound_wave[i]));
    }
}
