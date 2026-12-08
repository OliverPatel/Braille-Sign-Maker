sign_size = 80; //sign width/height mm
base_thickness = 3; //thickness mm
icon_height  = 0.6;    // raised icon height mm
icon_size = 0.68; // icon scale inside the sign (0-1)

standalone = true;

module plate_outline() { offset(r=8) square(84, center=true); }

module plaque() {
    color("#1f4e9c") linear_extrude(base_thickness) plate_outline();
    color("white") translate([0,0,base_thickness]) linear_extrude(icon_height*0.5)
        difference() { plate_outline(); offset(delta=-3) plate_outline(); }
}

module rounded_line(start_point, end_point, width) { hull() { translate(start_point) circle(d=width); translate(end_point) circle(d=width); } }
module rounded_rectangle(x_min,y_min,x_max,y_max,corner_radius=3) { hull() for (x=[x_min+corner_radius,x_max-corner_radius], y=[y_min+corner_radius,y_max-corner_radius]) translate([x,y]) circle(r=corner_radius); }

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