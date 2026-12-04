sign_size    = 80;   //sign width/height mm
base_thickness  = 3;    //thickness mm
icon_height  = 2;    // raised icon height mm
icon_size  = 0.68; // icon scale inside the sign (0-1)

$fn = 48;

standalone = true;

module plate_outline() { offset(r=8) square(84, center=true); }

module plaque() {
    color("#1f4e9c") linear_extrude(base_thickness) plate_outline();
    color("white") translate([0,0,base_thickness]) linear_extrude(icon_height*0.5)
        difference() { plate_outline(); offset(delta=-3) plate_outline(); }
}

module line(a, b, w) { hull() { translate(a) circle(d=w); translate(b) circle(d=w); } }
module rounded_rectangle(x0,y0,x1,y1,r=3) { hull() for (x=[x0+r,x1-r], y=[y0+r,y1-r]) translate([x,y]) circle(r=r); }

module man() {
    translate([0,88]) circle(r=9); // head
    rounded_rectangle(-13,45,13,77,4); // body
    for (s=[-1,1]) {
        if (s > 0) {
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