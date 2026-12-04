sign_size    = 80;   //sign width/height mm
base_thickness  = 3;    // thickness mm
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

module wheelchair() {
    translate([-6,89]) circle(r=8);// head
    polygon([[-14,79],[-1,79],[1,46],[-13,46]]);// body
    line([-6,60],[14,60],6);// arm
    line([-12,43],[16,43],7);// seat/thigh
    line([16,43],[27,17],7);// lower leg
    line([27,17],[37,20],6);// foot

    translate([0,28]) // wheel
        difference() {
            intersection() {
                circle(r=25);
                polygon([
                    [-30,-30],
                    [30,-30],
                    [15,0],
                    [0,0],
                    [0,30],
                    [-30,30]
                ]);
            }
            circle(r=19);
        }
    }
    
if (standalone){
    scale([sign_size/100,sign_size/100,1]) {
        plaque();
        color("white") translate([0,0,base_thickness]) linear_extrude(icon_height)
            scale(icon_size) translate([-8,-50]) wheelchair();
    }
}