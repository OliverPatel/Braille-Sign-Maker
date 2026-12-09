include <shapes.scad>

standalone = true;

module wheelchair() {
    translate([-6,89]) circle(r=8);// head
    polygon([[-14,79],[-1,79],[1,46],[-13,46]]);// body
    rounded_line([-6,60],[14,60],6);// arm
    rounded_line([-12,43],[16,43],7);// seat/thigh
    rounded_line([16,43],[27,17],7);// lower leg
    rounded_line([27,17],[37,20],6);// foot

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