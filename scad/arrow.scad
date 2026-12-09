include <shapes.scad> 

$fn = 48;

standalone = true;

direction = "down";

// Arrow pointing up
module arrow_up() {
    polygon([
        [  0,  50],   // tip
        [ 40,   5],   // right head corner
        [ 15,   5],   // right head inner
        [ 15, -50],   // right shaft bottom
        [-15, -50],   // left shaft bottom
        [-15,   5],   // left head inner
        [-40,   5]    // left head corner
    ]);
}

// Rotate the up arrow to the direction
module arrow() {
    if (direction == "up") {
        arrow_up();
    } else if (direction == "down") {
        rotate(180) arrow_up();
    } else if (direction == "left") {
        rotate(90) arrow_up();
    } else if (direction == "right") {
        rotate(-90) arrow_up();
    } else {
        echo("ERROR: direction must be \"up\", \"down\", \"left\" or \"right\"");
    }
}
if (standalone){
    scale([sign_size/100,sign_size/100,1]) {
        plaque();
        color("white") translate([0,0,base_thickness]) linear_extrude(icon_height)
            scale(icon_size) arrow();
    }
}