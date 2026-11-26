size    = 80;   // sign width/height mm
base_t  = 3;    //sign thickness mm
icon_t  = 2;    // raised icon height mm
icon_s  = 0.68; // icon scale inside the sign (0-1)

$fn = 48;

standalone = true;

module rr() { offset(r=8) square(84, center=true); }

module plaque() {
    color("#1f4e9c") linear_extrude(base_t) rr();
    color("white") translate([0,0,base_t]) linear_extrude(icon_t*0.5)
        difference() { rr(); offset(delta=-3) rr(); }
}

module line(a, b, w) { hull() { translate(a) circle(d=w); translate(b) circle(d=w); } }
module rrect(x0,y0,x1,y1,r=3) { hull() for (x=[x0+r,x1-r], y=[y0+r,y1-r]) translate([x,y]) circle(r=r); }

module woman() {
    translate([0,88]) circle(r=9); // head
    polygon([[-7.5,77],[7.5,77],[20,36],[-20,36]]); // body

    for (s=[-1,1]) {
        if (s > 0) {
            line([13,74], [22,49], 5);   // right arm
        } else {
            line([-13,74], [-22,49], 5); // left arm
        }
    }
    rrect(-10,5,-2,42,3); // left leg
    rrect(2,5,10,42,3); //right leg
}
if(standalone){
    scale([size/100,size/100,1]) {
        plaque();
        color("white") translate([0,0,base_t]) linear_extrude(icon_t)
            scale(icon_s) translate([0,-50]) woman();
    }
}
