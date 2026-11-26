size    = 80;   //sign width/height mm
base_t  = 3;    //thickness mm
icon_t  = 2;    // raised icon height mm
icon_s  = 0.75; // icon scale inside the sign (0-1)

$fn = 48;

standalone = true;

direction = "down";

module rr() { offset(r=8) square(84, center=true); }

module plaque() {
    color("#1f4e9c") linear_extrude(base_t) rr();
    color("white") translate([0,0,base_t]) linear_extrude(icon_t*0.5)
        difference() { rr(); offset(delta=-3) rr(); }
}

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
    scale([size/100,size/100,1]) {
        plaque();
        color("white") translate([0,0,base_t]) linear_extrude(icon_t)
            scale(icon_s) arrow();
    }
}