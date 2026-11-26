include <sound_data.scad>;

// Groove dimensions (in mm)
groove_length = 140; // groove length 
groove_width = 2.5;  // Width of groove at the top surface
min_depth = 0.5;     // Shallowest point of groove
max_depth = 4.5;     // Deepest point of groove

// Solid padding around the groove (in mm)
end_padding = 10;    // left and right padding
side_padding = 8;    // top and bottom padding
bottom_padding = 4;  // depth padding

// Auto-calculated total block size
total_length = groove_length + (2 * end_padding);
total_width = groove_width + (2 * side_padding);
total_height = max_depth + bottom_padding;

step_x = groove_length / (len(sound_wave) - 1);

// Helper function to map audio (-1.0 to 1.0) to depth
function get_depth(val) = min_depth + ((val + 1) / 2) * (max_depth - min_depth);

difference() {
    // Flat solid base block
    cube([total_length, total_width, total_height]);
    
    // Straight V-shaped depth groove centered inside the padding
    for (i = [0 : len(sound_wave) - 2]) {
        d1 = get_depth(sound_wave[i]);
        d2 = get_depth(sound_wave[i+1]);
        
        hull() {
            translate([end_padding + (i * step_x), total_width / 2, total_height - d1])
                cylinder(h = d1 + 1, r1 = 0.1, r2 = groove_width / 2, $fn=12);
                
            translate([end_padding + ((i + 1) * step_x), total_width / 2, total_height - d2])
                cylinder(h = d2 + 1, r1 = 0.1, r2 = groove_width / 2, $fn=12);
        }
    }
}
