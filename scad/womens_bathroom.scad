include <shapes.scad> 

standalone = true;

module woman() {
    translate([0,88]) circle(r=9); // head
    polygon([[-7.5,77],[7.5,77],[20,36],[-20,36]]); // body

    for (side=[-1,1]) {
        if (side > 0) {
            rounded_line([13,74], [22,49], 5);   // right arm
        } else {
            rounded_line([-13,74], [-22,49], 5); // left arm
        }
    }
    rounded_rectangle(-10,5,-2,42,3); // left leg
    rounded_rectangle(2,5,10,42,3);   //right leg
}
if(standalone){
    scale([sign_size/100,sign_size/100,1]) {
        plaque();
        color("white") translate([0,0,base_thickness]) linear_extrude(icon_height)
            scale(icon_size) translate([0,-50]) woman();
    }
}