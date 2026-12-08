include <mens_bathroom.scad>
include <womens_bathroom.scad>

unisex_standalone = true; // for main
standalone = false; //for sign to be able to call mens and womens

module unisex() {
    translate([-30,0]) man();
    translate([ 30,0]) woman();
    rounded_rectangle(-1.5,5,1.5,95,1.5);   // divider
}

if (unisex_standalone){
    scale([sign_size/100,sign_size/100,1]) {
        plaque();
        color("white") translate([0,0,base_thickness]) linear_extrude(icon_height)
            scale(icon_size*0.95) translate([0,-50]) unisex();
    }
}