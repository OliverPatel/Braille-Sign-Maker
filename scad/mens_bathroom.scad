include <shapes.scad> 



standalone = true;






module man() {
    translate([0,88]) circle(r=9); // head
    rounded_rectangle(-13,45,13,77,4); // body
    for (side=[-1,1]) {
        if (side > 0) {
            rounded_rectangle(16,45,22,77,3); // right arm
        } else {
            rounded_rectangle(-22,45,-16,77,3); // left arm
        }
    }
    rounded_rectangle(-12,5,-1,50,3); // left leg
    rounded_rectangle(1,5,12,50,3); // right leg
}

if(standalone){
    scale([sign_size/100,sign_size/100,1]) {
        plaque();
        color("white") translate([0,0,base_thickness]) linear_extrude(icon_height)
            scale(icon_size) translate([0,-50]) man();
    }
}