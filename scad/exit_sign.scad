sign_size = 80;// sign width/height  mm
base_thickness = 3; //thickness in mm
icon_height  = 0.6;    // raised icon height mm
icon_size = 0.78;// icon scale inside the sign (0-1)

standalone = true;

module plate_outline() { offset(r=8) square(84, center=true); }

module plaque() {
    color("#1f4e9c") linear_extrude(base_thickness) plate_outline();
    color("white") translate([0,0,base_thickness]) linear_extrude(icon_height*0.5)
        difference() { plate_outline(); offset(delta=-3) plate_outline(); }
}

module rounded_line(start_point, end_point, width) { hull() { translate(start_point) circle(d=width); translate(end_point) circle(d=width); } }

module runner() {
    translate([50,84]) circle(r=8);// head
    rounded_line([40,70], [30,48], 12);// body 

    rounded_line([42,60], [60,60], 6); // front arm

    // back arm
    rounded_line([36,72], [20,72], 7); // upper arm
    rounded_line([12,60], [20,72], 6); //lower arm

    // front leg
    rounded_line([30,46], [46,37], 7); // upper leg
    rounded_line([46,37], [48,14], 7); // lower leg

    // back leg
    rounded_line([28,50], [18,30], 7); //upper leg
    rounded_line([17,30], [0,30], 7); // lower leg
}

module door() {
    polygon([[68,14],[100,10],[100,94],[68,90]]); // door
}

module exit_icon() {
    runner();
    door();
}

if(standalone){
    scale([sign_size/100,sign_size/100,1]) {
        plaque();
        color("white") translate([0,0,base_thickness]) linear_extrude(icon_height)
            scale(icon_size) translate([-50,-50]) exit_icon();
    }
}