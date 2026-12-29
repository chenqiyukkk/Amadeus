varying vec3 ref;
varying vec3 comb;
varying vec2 st;
varying vec3 norm;
uniform float yaw,turn,stroke,drag,clockPhase,speed;
uniform vec4 swing, gravity, groom, flow;
uniform float side,wardrobe;
uniform mat3 torso;
uniform int form,lining,part;
void main(){
   ref=position;
   st=uv;
   vec3 p=position;
   float theta=abs(yaw);
   float profile=smoothstep(.26,1.54,theta);
   if(form==0){
     float a=smoothstep(42.,162.,p.z)*exp(-pow(abs((p.y-436.)/102.),2.));
     p.x+=4.5*sign(yaw)*a*profile;
     // An anime nose reads as a small bridge line until its contour
     // reaches the silhouette. Ease out of the flatter centre pose.
     p.z-=5.*a*exp(-pow(abs((abs(p.x)-78.)/65.),2.))*profile;
     p.z-=40.*exp(-pow(abs((p.y-470.)/35.),2.)-pow(abs(p.x/21.),2.))*(1.-smoothstep(.59,1.36,theta));
   }
   if(form==1||form==3){
     float orig=ref.x+7.;
     float a=smoothstep(199.,360.,p.y)*(1.-smoothstep(76.,154.,abs(orig)))*smoothstep(210.,260.,p.z);
     p.x-=sign(yaw)*20.*sin(2.*theta)*a;
     p.z-=12.*sin(theta)*a;
     float temple=smoothstep(61.,138.,-sign(yaw)*orig)*smoothstep(237.,331.,ref.y)*(1.-smoothstep(398.,497.,ref.y));
     p.z-=smoothstep(.33,1.38,theta)*temple*21.*smoothstep(110.,194.,ref.z);
     float away=smoothstep(90.,152.,sign(yaw)*orig)*smoothstep(209.,322.,ref.y)*(1.-smoothstep(427.,541.,ref.y));
     p.x-=sign(yaw)*away*22.*sin(theta*1.92);
     float visible=smoothstep(-12.,64.,-sign(yaw)*orig)*smoothstep(.10,1.26,theta);
     if(part==2){
       float az=abs(st.x-.5)*3.630;
       float rake=smoothstep(.32,.68,az)*(1.-smoothstep(.72,1.06,az))*smoothstep(231.,391.,ref.y);
       float align=1.-smoothstep(.05,.69,theta);
       p.x+=sign(orig)*(orig>0.?18.:11.)*rake*align;
       p.y-=rake*align*18.;
       p.y+=7.*(1.-smoothstep(.05,.18,az))*pow(st.y,3.)*(1.-profile);
       p.y+=4.*smoothstep(.07,.28,az)*(1.-smoothstep(.41,.58,az))*pow(st.y,3.)*(1.-visible);
       p.y+=(10.-21.*smoothstep(.8,1.21,az))*smoothstep(.46,.66,az)*(1.-smoothstep(1.22,1.51,az))*st.y*st.y*(1.-visible);
       p.y-=29.*smoothstep(.71,1.16,az)*(1.-smoothstep(1.24,1.62,az))*st.y*st.y*sin(theta*2.)*smoothstep(0.,105.,-sign(yaw)*orig);
       p.z-=25.*visible*smoothstep(.64,.945,az)*(1.-smoothstep(.98,1.22,az))*pow(st.y,3.);
       p.x-=sign(orig)*33.*visible*smoothstep(.55,1.00,az)*(1.-smoothstep(1.22,1.68,az))*smoothstep(116.,299.,ref.y);
     }
     // At three-quarter views an uncorrected frontal hairline forms a
     // stack of shelves. Constrain its free edge to the arched hair part
     // on the lateral model sheet; the rest of each rail follows smoothly.
     if(part==2){
       float az=abs(st.x-.5)*3.630;
       float dir=sign(orig);
       float slope=clamp(az/.424,0.,1.);
       float bend=clamp((az-.424)/.54,0.,1.);
       float high=440.-185.*pow(slope,1.53)+135.*pow(bend,.95);
       float depth=282.-89.*pow(slope,1.62)-48.*bend-55.*bend*bend;
       float a=visible*(1.-smoothstep(.819,1.116,az))*smoothstep(.01,.215,az);
       p.y=mix(p.y,16.+(high-16.)*st.y*st.y,a);
       p.z=mix(p.z,depth+(high-16.)*(1.-st.y*st.y)*.212,a*smoothstep(.58,.913,st.y));
       p.x+=dir*a*(46.+24.*smoothstep(1.12,1.51,theta))*smoothstep(.086,.364,az)*(1.-smoothstep(.457,.82,az))*st.y*st.y;
       // Hold the side part outside the scalp even when the depth sweep
       // is tangent to the skull. Include the hidden half of the ribbon.
       float d=clamp((p.z-48.)/222.,0.,1.);
       float fit=191.*sqrt(max(0.,1.-pow(d,2.6)));
       float keep=visible*smoothstep(.89,1.37,theta)*smoothstep(.22,.38,az)*(1.-smoothstep(1.07,1.36,az))*smoothstep(130.,203.,p.y);
       p.x+=dir*max(0.,fit-abs(p.x))*keep;
       float wing=smoothstep(.39,.933,az)*(1.-smoothstep(.94,1.19,az))*visible;
       p.x+=dir*22.*wing*smoothstep(.61,.96,st.y);
       // Interpolate the location of the *part*, not the height of two
       // different hairlines. Keeps a single taper during a three-quarter turn.
       float ridge=.318+.106*visible;
       float inside=clamp(az/ridge,0.,1.);
       float outside=clamp((az-ridge)/(.30+.24*visible),0.,1.);
       float lip=440.-186.*pow(inside,1.51)+mix(170.,135.,visible)*pow(outside,.90);
       float reach=smoothstep(.15,.45,theta)*(1.-smoothstep(1.075,1.46,theta))*smoothstep(30.,82.,-sign(yaw)*orig);
       float tip=smoothstep(.032,.241,az)*(1.-smoothstep(.586,.802,az));
       p.y=mix(p.y,16.+(lip-16.)*st.y*st.y,reach*tip);
       float air=sin(2.*theta)*smoothstep(243.,408.,ref.y)*(1.-smoothstep(.09,.36,az));
       p.x-=sign(yaw)*13.*air;
     }
     if(part==24||part==25||part==26||part==27) {
       float root=smoothstep(155.,303.,ref.y);
       float follow=smoothstep(.12,1.33,theta);
       float temp=visible*root;
       float point=smoothstep(273.,425.,ref.y);
       if(part==24) {
          p.x+=side*temp*((36.-12.*st.x)*(1.-smoothstep(345.,524.,ref.y))+5.*st.x);
          p.z-=temp*(80.-53.*st.x+22.*point)*(1.-smoothstep(396.,552.,ref.y));
          p.y-=temp*38.*sin(st.y*3.141593)*smoothstep(194.,301.,ref.y);
          p.x+=side*7.*root*(1.-visible);
          p.x-=side*41.*smoothstep(405.,584.,ref.y)*st.x;
       }else if(part==25){
          p.x+=side*temp*(16.+17.*point);
          p.z-=temp*(55.+68.*point);p.x+=side*root*12.;
          p.y-=temp*51.*smoothstep(202.,399.,ref.y);
          p.z-=temp*26.;
       }else if(part==26){
          p.x+=side*(temp*(42.-18.*point)+root*9.);
          p.z-=temp*21.;
       }else{
          p.x-=side*temp*14.;p.z-=temp*18.;
          p.y-=16.*st.y*st.y*max(follow,.27);
       }
       float thrown=(1.-visible)*sin(2.*theta)*point;
       p.x+=side*thrown*(part==26?21.:10.);
       p.z+=thrown*(part==26?21.:25.);
       if(part==25||part==26){
         float far=smoothstep(19.,104.,sign(yaw)*orig)*smoothstep(.17,.71,theta)*(1.-smoothstep(1.11,1.49,theta));
         p.x-=side*far*(part==25?19.:7.)*root;
         p.z-=far*(part==25?15.:7.)*root;
       }
       p.x+=swing.x*pow(st.y,3.)*(part==24?14.:7.);
     }
     if(part==5){
       float shoulder=smoothstep(84.,208.,ref.y)*(1.-smoothstep(300.,500.,ref.y));
       p.x+=side*visible*shoulder*(59.-12.*st.x);
       p.z-=visible*shoulder*(30.-16.*st.x);
     }
     if(part==5||part==13||part==14||part==17){
       // A three-quarter correction: fan out the far temporal ribbon
       // from its root. At the front and the true profile it is at rest.
       float reach=smoothstep(.05,.70,theta)*(1.-smoothstep(.86,1.4,theta));
       float combed=smoothstep(155.,363.,ref.y)*(1.-smoothstep(498.,843.,ref.y));
       float fringe=reach*combed*smoothstep(47.,115.,sign(yaw)*orig);
       float tip=part==5?st.x:(part==13?.68:part==14?.23:.43);
       p.x+=side*fringe*(17.+31.*tip);
       p.z+=fringe*(24.+79.*tip);
     }
     if(part==14||part==17){
        float stem=(1.-smoothstep(341.,457.,ref.y));
        p.x+=side*stem*16.;
        p.z-=stem*26.;
     }
     if(part==9 || part==23||part==15||part==22){
       p.z-=visible*smoothstep(215.,351.,ref.y)*(part==9?43.:16.);
       if(part==15){p=position; p.x-=side*24.*visible; p.z-=28.*visible;}
       if(part==22){
          p.x-=side*visible*45.*(1.-smoothstep(280.,364.,ref.y));
          p.z-=42.*visible;
       }
       if(part==9||part==23){
         float yy=smoothstep(213.,402.,ref.y);
         float depth=mix(237.,125.,yy)+sin(yy*3.77)*(-16.)+9.*(1.-st.x);
         p.z=mix(p.z,depth+(part==9?13.:1.),smoothstep(.09,.858,theta));
         p.y-=(part==9?38.:18.)*st.y*st.y*smoothstep(.12,1.13,theta);
         p.x+=side*(part==9?9.:4.)*st.y*st.y;
         p.z-=visible*(part==9?15.:9.)*st.y;
         if(part==23){
           float tucked=smoothstep(.23,.93,theta)*smoothstep(.29,.76,st.y);
           p.x-=side*17.*tucked;
           p.z-=16.*tucked;
         }
       }
     }
     if(part==8||part==16||part==10){
       p.z-=smoothstep(.26,1.1,theta)*20.*st.y;
       float far=smoothstep(0.,20.,sign(yaw)*orig)*smoothstep(.07,.49,theta);
       p.y-=26.*far*st.y*st.y;
       p.x-=side*11.*far*st.y*st.y;
     }
     if(part==21) {
       p.z+=10.*smoothstep(310.,391.,ref.y)*(1.-st.x);
       p.z+=6.*st.x*smoothstep(.36,1.38,theta)*smoothstep(292.,386.,ref.y);
       p.y-=12.*st.y*st.y*profile;
     }
     if(part==8||part==9||part==10||part==16) {
       p.x+=swing.x*9.*pow(st.y,3.);
       p.y+=abs(swing.x)*1.2*st.y;
     }
   }
   // Follow the cheek and leave the outer helix visible as the head turns.
   if(form==3){
     float facing=smoothstep(-4.,49.,-sign(yaw)*ref.x);
     float lean=smoothstep(.45,1.48,theta)*facing;
     float bridge=smoothstep(223.,387.,ref.y)*(1.-smoothstep(453.,825.,ref.y));
     if(part==5||part==17||part==14||part==13||part==26||part==24||part==30||part==31){
       float free=(part==26||part==14)?1.19:part==24?.95:1.;
       p.z-=lean*bridge*free*(28.-(part==5||part==24||part==30?22.:3.)*st.x);
       if(part==30||part==31){
          float fade=smoothstep(94.,237.,ref.y);
          float cheek=fade*(1.-smoothstep(555.,806.,ref.y));
          float near=lean*cheek,wind=pow(st.y,2.7);
          p.x+=side*near*(12.+17.*sin(3.14159*st.x));
          if(part==31)p.x+=side*16.*fade*(1.-smoothstep(453.,708.,ref.y));
          p.z-=near*(part==31?24.:8.+11.*(1.-st.x));
          float far=smoothstep(.03,.66,theta)*(1.-smoothstep(1.16,1.58,theta))*smoothstep(60.,110.,sign(yaw)*ref.x);
          float comb=part==31?.058:st.x;
          p.z+=far*cheek*(-23.+37.*comb);p.x-=far*cheek*side*(16.-27.*comb);
          p.x+=swing.x*wind*(part==31?22.:9.);
       }
       if(part==26)p.x+=side*17.*facing*smoothstep(.23,.87,theta)*bridge;
     }
   }
   if(form==3){
     float here=smoothstep(0.,97.,-sign(yaw)*ref.x);
     float temple=smoothstep(213.,325.,ref.y)*(1.-smoothstep(445.,637.,ref.y));
     float front=(1.-smoothstep(.68,1.07,theta));
     float sideUpper=smoothstep(175.,335.,ref.y)*(1.-smoothstep(408.,690.,ref.y));
     if(part==24){
       p.z-=48.*temple*front;
       p.x-=side*here*temple*(11.+23.*st.x)*front;
     }else if(part==30){
       p.z+=temple*(10.*front+18.*here*front+5.*st.x);
       p.x+=side*here*sideUpper*(9.+10.*sin(st.x*3.1416));
       p.x+=side*(1.-here)*front*temple*(1.-smoothstep(.21,.62,theta))*3.;
     }else if(part==5){
       p.x-=side*here*sideUpper*11.;p.z-=sideUpper*(8.+11.*front);
     }else if(part==26){
       p.z-=27.*temple*front;p.x-=side*here*14.*sideUpper;
     }else if(part==27||part==21||part==8||part==16||part==10){
       float heel=smoothstep(.42,1.24,theta)*smoothstep(240.,441.,ref.y);
       p.z-=heel*(part==27?7.:14.);
       p.y-=heel*11.;
     }
   }
   if(part==2||part==8||part==16||part==10||part==21||part==27) {
      // Sweep the centre lock just clear of the far eye in a three-quarter
      // turn. This is the same sloping surface in all views.
      float arc=smoothstep(.249,.72,theta)*(1.-smoothstep(.93,1.337,theta));
      float sweep=arc*smoothstep(194.,376.,ref.y);
      float far=sign(yaw)*(ref.x+7.);
      float tip=smoothstep(-49.,1.,far)*(1.-smoothstep(63.,122.,far));
      p.x-=sign(yaw)*sweep*tip*23.;
      p.y-=sweep*tip*(4.+17.*smoothstep(12.,51.,far));
      p.z-=sweep*tip*3.;
   }
   if(form==3&&part>=32&&part<=34){
     float near=profile*smoothstep(37.,80.,-sign(yaw)*ref.x);
     float across=sin(2.*theta);
     float rise=smoothstep(250.,385.,ref.y);
     float veil=smoothstep(88.,139.,sign(yaw)*ref.x)*rise;
     if(part==34){
       float incline=smoothstep(.036,.622,theta)*smoothstep(7.,55.,-sign(yaw)*ref.x);
       float mid=smoothstep(137.,251.,ref.y)*(1.-smoothstep(314.,401.,ref.y));
       p.x+=side*(near*rise*61.+incline*mid*36.);
       p.z-=near*rise*(94.+31.*st.y)+incline*mid*(39.+16.*near);
       p.y-=near*rise*12.+incline*mid*15.;
       p.x+=side*st.y*(7.+swing.x*12.);
       p.z-=24.*across*veil;
       p.y-=11.*veil;
     }else{
       float wind=pow(st.y,2.73);
       float tail=smoothstep(482.,765.,ref.y);
       p.z-=near*(38.+17.*tail);
       p.x+=side*(.4+near)*rise*(16.+26.*tail);
       if(part==32){
         p.z+=10.*across*rise;
         p.z-=near*rise*(17.-13.*tail);
         p.x+=side*(.5-st.x)*6.*rise*(1.-tail);
         p.z+=16.*(1.-near)*tail;
         p.x-=side*wind*(10.+near*5.);
       }else{
         p.z+=9.*(1.-near)*tail;
         p.x+=side*(5.+11.*wind)*rise;
       }
       p.z-=across*veil*19.;
       p.x+=wind*(swing.x*42.+swing.z*27.);
     }
   }
   if(form==2||form==3||form==5){
     float down=smoothstep(395.,1020.,p.y);
     if(form==2){
        float ridge=sin(st.x*3.14159);
        float flare=smoothstep(355.,1070.,p.y)*(1.-smoothstep(1110.,1720.,p.y));
        // The back arc already includes the volume under the nape.
        // Float only the two outer layers of the long hair.
        p.z-=31.*flare*ridge*(1.-smoothstep(.39,.91,ridge));
        p.x*=1.+.066*down;
     }
     if(form==3){
       float collar=smoothstep(464.,799.,p.y)*(1.-smoothstep(10.,85.,ref.z))*smoothstep(107.,178.,abs(ref.x));
       if(part==6||part==7||part==18||part==19)p.z-=(part==7?45.:62.)*collar;
     }
     if(part==36){
       float root=smoothstep(411.,634.,p.y);
       float far=smoothstep(.4,1.25,theta)*smoothstep(41.,123.,sign(yaw)*ref.x);
       p.z+=root*((-46.+83.*far)+(1.-st.x)*2.*far);
       p.x-=side*(16.+far*15.)*root;
       float near=smoothstep(26.,112.,-sign(yaw)*ref.x)*smoothstep(.53,1.36,theta);
       float fold=smoothstep(442.,705.,ref.y)*(1.-smoothstep(755.,1013.,ref.y));
       p.z-=near*(fold*31.+5.*(1.-st.x));
       p.x+=near*side*fold*5.;
     }
     if(part==40){
       float flank=smoothstep(.79,1.52,theta);
       float wind=swing.x*9.*pow(st.y,2.51);
       p.x+=wind;
       p.z+=(flank-1.)*32.;
       p.y-=(1.-flank)*12.*st.y;
     }
     if(part>=37&&part<=39){
        float pend=pow(st.y,2.08);
        float h=sin(clockPhase*.7+side*.57+st.y*1.6+float(part-37)*.34);
        p.z+=pend*(37.*swing.z*side+17.*speed*h);
        p.y+=pend*side*(part==37?-19.:part==38?14.:20.);
     }
     if(part==18){
       // The inner, darker nape sits behind the cheek, between the outer
       // temple and the mass behind the shoulder. Keep the far side covered.
       float rise=smoothstep(256.,464.,ref.y)*(1.-smoothstep(601.,831.,ref.y));
       float fill=smoothstep(.04,.68,theta)*(1.-smoothstep(.93,1.44,theta))*rise*smoothstep(65.,128.,sign(yaw)*ref.x);
       p.z+=fill*(156.+24.*smoothstep(461.,615.,ref.y))*(1.-st.x);
       p.x+=side*fill*(41.-25.*st.x);
     }
     bool front=part==43||part==5||part==13||part==14||part==17||part==26||part==30||part==31||part==32||part==33;
     float delay=front?.42:(form==2?.88:form==5?1.:.84);
     float tip=smoothstep(485.,front?852.:1300.,p.y);
     float amount=mix(swing.y,swing.z,smoothstep(621.,1310.,p.y));
     float delta=(turn-yaw)*down*delay+tip*amount*delay;
     vec2 v=vec2(p.x,p.z-28.);
     p.x=v.x*cos(delta)+v.y*sin(delta);
     p.z=28.+v.y*cos(delta)-v.x*sin(delta);
     p.x+=tip*(amount*61.+swing.w*(front?28.:12.)+5.*speed*sin(clockPhase+.8+ref.y*.004));
     p.z-=tip*(form==2?1.:.32)*(17.*sin(clockPhase+.36)*speed+22.*abs(amount));
     if(front){
       float hem=smoothstep(486.,674.,ref.y);
       float away=smoothstep(.12,1.21,theta)*smoothstep(-45.,72.,-sign(yaw)*ref.x);
       p.z+=hem*(39.-away*30.);
       p.x+=side*hem*(6.+away*32.);
     }
     if(form==5){
       p.z+=(26.-22.*smoothstep(.31,1.33,theta))*down;
       // Lift the lower curl along the chest normal (not camera depth),
       // keeping the tip in front of the lapel throughout head lag.
       float clearance=smoothstep(806.,1108.,ref.y)*(16.+50.*smoothstep(.25,1.21,theta)+28.*abs(amount));
       p.x+=clearance*sin(turn-yaw);
       p.z+=clearance*cos(turn-yaw);
     }
     // Only the hanging lengths tend toward gravity. Roots stay attached;
     // front curls clear the chest as the spine bows and then settle late.
     float pendant=smoothstep(517.,form==5?1136.:1374.,p.y);
     float freeY=max(0.,p.y-504.);
     float balance=form==5?.86:front?.58:form==2?.43:.57;
     float nod=clamp(gravity.x+.32*gravity.z,-.51,.76);
     float cant=clamp(gravity.y+.26*gravity.w,-.42,.42);
     float k=pendant*balance;
     p.x-=k*freeY*sin(cant);
     p.z+=k*(freeY*sin(nod)+18.*gravity.z);
     p.y-=k*freeY*(1.-cos(cant)*cos(nod));
     float loose=part==28?.86:part==29?1.22:part==20?.68:part==37?.58:part==38?.77:part==39?1.19:.18;
     float lift=tip*loose*(21.*swing.w+14.*sin(clockPhase+ref.y*.005)*speed+44.*amount);
     p.x+=lift;p.z-=.4*abs(lift);
     p.y-=tip*abs(amount)*12.;
   }
   if(form==3){
     float faceOn=1.-smoothstep(.02,.72,theta);
     float cheek=smoothstep(236.,379.,ref.y)*(1.-smoothstep(454.,612.,ref.y));
     if(part==9||part==23||part==26||part==25||part==22||part==5||part==24){
       p.x+=side*(side>0.?9.:4.4)*cheek*faceOn;
     }
     if(part==27)p.y-=7.*st.y*faceOn;
     if(part==25){
       float arc=smoothstep(.13,.55,theta)*(1.-smoothstep(1.04,1.36,theta));
       float apex=arc*smoothstep(31.,69.,-sign(yaw)*ref.x)*smoothstep(200.,277.,ref.y)*(1.-smoothstep(310.,355.,ref.y));
       p.y-=25.*apex;
       float far=smoothstep(19.,72.,sign(yaw)*ref.x);
       p.z-=28.*far*sin(2.*theta)*smoothstep(278.,357.,ref.y);
     }
     if(part==27||part==8||part==16||part==10||part==21){
        float near=smoothstep(0.,50.,-sign(yaw)*ref.x);
        p.x-=sign(yaw)*(8.+5.*near)*smoothstep(243.,408.,ref.y)*sin(2.*theta);
     }
   }
   if(form==3){
      // These wide roots live under the crown. The pointed wisps emerge
      // individually as the hair curves round the temple, never all at once.
      if(part==30||part==24||part==25||part==9||part==15||part==5){
        float seat=(1.-smoothstep(127.,222.,ref.y));
        p.x*=1.-.24*seat;p.z*=1.-.27*seat;
      }
      if(part==30||part==5||part==14||part==17||part==31||part==26||part==13){
        float near=profile*smoothstep(41.,90.,-sign(yaw)*ref.x);
        float below=smoothstep(371.,729.,ref.y);
        float drift=(part==30?1.:part==31?1.08:.85);
        float edge=(part==5||part==30)?st.x:.09;
        p.z-=near*below*(36.+10.*(1.-edge))*drift;
        p.x+=side*below*(7.+13.*near)*drift;
        p.y+=smoothstep(469.,825.,ref.y)*(part==30?54.:part==31?90.:44.)*drift;
      }
   }
   // Part the mantle behind the near ear in profile, preserving the
   // volume over the nape. No ear cut-out in the frontal drawing.
   if(form==2||part==6||part==7||part==20){
      float near=smoothstep(.87,1.48,theta)*smoothstep(60.,179.,-sign(yaw)*ref.x);
      float cut=smoothstep(262.,383.,ref.y)*(1.-smoothstep(441.,628.,ref.y));
      p.z-=near*cut*41.*smoothstep(-191.,-70.,ref.z);
      p.x-=sign(ref.x)*near*cut*13.;
   }
   if(part==2){
     float near=smoothstep(.72,1.40,theta)*smoothstep(90.,161.,-sign(yaw)*ref.x);
     float rim=smoothstep(193.,366.,ref.y)*(1.-smoothstep(4.,93.,ref.z));
     p.x-=sign(ref.x)*near*rim*18.;
     p.y+=near*rim*6.5;
   }
   if(form==4){
     p.y+=2.*smoothstep(.52,1.36,theta);
     float passage=smoothstep(.275,.887,theta)*smoothstep(0.,1.,-side*sign(yaw));
     p.x+=side*passage*(23.+11.*smoothstep(.12,.62,st.y));
     p.z-=12.*passage*smoothstep(.92,1.41,theta);
     p.x+=side*passage*smoothstep(.81,1.38,theta)*(30.-11.*st.y);
     p.z-=11.*passage;
     p.z+=(p.z+12.)*.113*passage;
     p.y-=5.3*passage;
     p.x+=side*smoothstep(.28,.87,st.y)*passage*3.5;
     p.x+=side*passage*smoothstep(206.,362.,ref.y)*(1.-smoothstep(360.,442.,ref.y))*27.;
   }
   // Keep the long side section in a smooth arc, tucking one
   // fine, separated point beneath the wider part of the fringe.
   if(part==2||part==8||part==10||part==16||part==21||part==27){
     float cut=smoothstep(.8,1.36,theta)*smoothstep(139.,228.,p.z)*smoothstep(241.,361.,p.y);
     float helix=1.-smoothstep(382.,461.,p.y);
     p.z+=cut*(12.+10.*helix);
     if(part==2){
        p.z-=cut*(1.-smoothstep(381.,420.,p.y))*13.;
        p.y-=cut*pow(st.y,3.)*11.;
     }
     if(part==10||part==16)p.y+=cut*st.y*14.;
   }
   // Sagittal fall from the crown to the nape, registered to the
   // lateral portrait. The contour is shared by the rear strips, not
   // painted over on one side. Keep the depth derivative monotone.
   if(form==1||form==2||form==3||form==5){
      float rear=smoothstep(34.,247.,-p.z);
      float cap=smoothstep(15.,63.,p.y)*(1.-smoothstep(164.,273.,p.y));
      float neck=smoothstep(254.,415.,p.y)*(43.+35.*smoothstep(457.,660.,p.y));
      float arc=neck*(1.-smoothstep(644.,1375.,p.y));
      if(form!=2)p.z+=rear*(arc-27.*cap);
      if(part==2||part==8||part==21||part==16||part==10){
        float station=smoothstep(.58,1.36,theta)*smoothstep(205.,302.,p.z);
        float band=smoothstep(196.,327.,p.y)*(1.-smoothstep(363.,413.,p.y));
        p.z+=station*band*5.;
      }
   }
   // Share one continuous vault between the fringe and back panels.
   // Follow the lateral guide without a change in curvature at the crown.
   if(form==1||form==2||form==3){
      float u=clamp((p.y-16.)/321.,.0,1.);
      float latitude=sqrt(max(.00001,u*(2.-u)));
      vec2 center=vec2(-7.,22.);
      vec2 radii=vec2(259.,p.z>22.?312.:304.)*latitude;
      vec2 rad=(p.xz-center)/radii;
      float r=length(rad);
      if(r>.0001){
        float lead=1.-smoothstep(130.,263.,p.y);
        float trail=1.-smoothstep(158.,282.,p.y);
        float shade=mix(trail,lead,smoothstep(-92.,131.,p.z));
        float scale=form==3?min(1.,1.012/r):1./r;
        p.xz=center+(p.xz-center)*mix(1.,scale,shade);
      }
   }
   if(part==2){
      float root=smoothstep(.53,1.10,theta)*smoothstep(91.,142.,-sign(yaw)*ref.x);
      float seat=root*smoothstep(203.,342.,p.y)*smoothstep(-66.,-10.,ref.z)*(1.-smoothstep(6.,97.,ref.z));
      p.y-=18.*seat;
      p.x+=sign(ref.x)*seat*12.;
   }
   // Keep the rear rim and helix separated at the tangent view.
   if(form==4){
      float view=smoothstep(.33,.94,theta)*smoothstep(0.,1.,-side*sign(yaw));
      float root=1.-smoothstep(355.,459.,ref.y);
      p.z+=view*(4.+7.*root);
      p.x+=view*side*(6.+13.*root);
   }
   if(part==21||part==16||part==8||part==10){
      float arc=smoothstep(.11,.49,theta)*(1.-smoothstep(.78,1.25,theta));
      float near=smoothstep(-2.,39.,-sign(yaw)*ref.x);
      float sweep=smoothstep(210.,335.,ref.y)*(1.-smoothstep(372.,453.,ref.y));
      p.x-=side*arc*near*sweep*(part==21?29.:12.);
   }
   if(form==1||form==3){
      float far=smoothstep(73.,169.,sign(yaw)*ref.x);
      float arc=smoothstep(.10,.56,theta)*(1.-smoothstep(1.27,1.53,theta));
      float high=smoothstep(97.,207.,p.y)*(1.-smoothstep(245.,361.,p.y));
      float push=far*arc*high*smoothstep(86.,236.,p.z);
      p.z-=push*19.;p.x-=sign(yaw)*push*13.;
   }
   if(form==2||part==6||part==7||part==18||part==19||part==20||part==28||part==29||(part>=35&&part<=39)){
      // Long hair clears the shoulder blades, folds back in near the
      // lower back and separates into tapered tips. The bend is shared
      // in physical length so the layers do not shear while turning.
      float y=ref.y;
      float root=smoothstep(482.,938.,y);
      float settle=smoothstep(888.,1366.,y);
      float curl=smoothstep(1377.,1777.,y);
      float depth=smoothstep(38.,272.,-ref.z);
      float bow=48.*root-152.*settle+97.*curl;
      if(part==39||part==38)bow+=26.*smoothstep(974.,1446.,y)*smoothstep(241.,368.,-ref.z);
      p.z-=depth*bow;
      p.x*=1.-.041*settle+.022*curl;
   }
   if(part==41){
      float near=smoothstep(.62,1.42,theta)*smoothstep(0.,65.,-sign(yaw)*ref.x);
      p.x+=near*side*32.*(1.-smoothstep(362.,437.,ref.y));
      p.z-=near*19.*smoothstep(.44,.89,st.x)*(1.-smoothstep(379.,470.,ref.y));
      p.y+=near*20.*smoothstep(208.,332.,ref.y);
   }
   if(part==36){
       // A pendant section straightens just outside the cheek before
       // disappearing under the long lock. Hold the root around the ear.
       float near=smoothstep(.47,1.43,theta)*smoothstep(13.,102.,-sign(yaw)*ref.x);
       float rise=smoothstep(194.,334.,ref.y);
       float tail=smoothstep(545.,709.,ref.y);
       float axis=113.+6.*smoothstep(310.,455.,ref.y)-53.*tail;
       float pull=near*rise*(1.-smoothstep(719.,849.,ref.y));
       float width=70.+45.*smoothstep(331.,483.,ref.y)-37.*tail;
       float line=axis-width*st.x+2.*swing.x+4.*swing.y;
       p.z=mix(p.z,line,pull);
   }
   // Curve the outer strands into the centre lock at a tangent view.
   // A broader underside prevents slits of background between the tips.
   if(part==21||part==27||part==40){
      float edge=smoothstep(.90,1.39,theta)*smoothstep(262.,383.,ref.y);
      if(part==21){
         float end=clamp((ref.y-327.)/116.,0.,1.);
         float outer=345.-25.*end-45.*end*end;
         float inner=239.+6.*end+29.*end*end;
         p.z=mix(p.z,mix(outer,inner,st.x)+4.*st.x*(1.-st.x)*(1.-end),edge);
         p.y+=edge*(10.+.1*st.x+3.*st.x*(1.-end));
      }
      if(part==27){p.z-=edge*4.;p.y-=edge*9.;}
      if(part==40){p.z+=edge*9.;p.y-=edge*15.;}
   }
   if(part==2){
      float edge=smoothstep(.89,1.47,theta)*smoothstep(281.,387.,ref.y);
      float a=abs(st.x-.5)*3.63;
      float tip=1.-smoothstep(.043,.145,a);
      p.y+=edge*tip*7.;
      p.z-=edge*tip*1.;
   }
   // Give the temple one arcing hairline. It opens at the brow, then
   // runs nearly straight past the cheek before bending into the curl.
   if(part==36){
      float n=smoothstep(.55,1.54,theta)*smoothstep(51.,120.,-sign(yaw)*ref.x);
      float rise=smoothstep(322.,469.,ref.y);
      float taper=1.-smoothstep(568.,744.,ref.y);
      float settle=n*taper;
      p.z+=settle*((18.-31.*rise)*(1.-.59*st.x)-1.*smoothstep(417.,547.,ref.y));
   }
   if(part==2){
      float n=smoothstep(.42,1.50,theta)*smoothstep(50.,130.,-sign(yaw)*ref.x);
      float strip=smoothstep(82.,144.,p.z)*(1.-smoothstep(150.,206.,p.z));
      p.y-=n*strip*smoothstep(284.,351.,p.y)*2.5;
      p.z-=6.5*n*strip*smoothstep(240.,397.,p.y);
   }
   if(part==27||part==40){
      float fringe=smoothstep(.26,.57,theta)*(1.-smoothstep(.89,1.29,theta));
      float other=smoothstep(0.,.62,sign(yaw)*side);
      float pass=other*fringe*smoothstep(218.,358.,ref.y);
      p.x-=side*pass*(part==27?22.:11.);
      p.z-=pass*(part==27?14.:12.);
   }
   if(form==4){
      // Keep the earlobe in scale at the tangent view and let the
      // temporal curtain just overlap its root at the three-quarter view.
      float n=smoothstep(.04,.92,theta);
      p.y=422.+(p.y-422.)*(1.-.061*n);
      p.z=(p.z+17.)*(1.-.063*n)-14.;
   }
   if(form==0){
      float easeOut=smoothstep(.92,1.47,theta);
      float lower=smoothstep(551.,631.,ref.y);
      float bridge=exp(-pow(abs((ref.y-470.)/17.),2.)-pow(abs(ref.x/27.),2.));
      p.z-=bridge*5.8*easeOut;
      p.y-=lower*3.3*easeOut;
      p.z-=lower*3.7*easeOut;
      float chin=smoothstep(532.,642.,ref.y);
      p.y-=7.4*chin*profile;
      p.z-=2.6*chin*profile;
   }
   // Split the fine pen stroke at the outer tip of the fringe. Carry
   // the scalp in towards the forehead and let the narrow rail describe
   // the negative space between the two points.
   if(part==2||part==21||part==8||part==10||part==16||part==27||part==40){
      float sideLook=smoothstep(.68,1.50,theta);
      float hair=smoothstep(260.,376.,p.y)*(1.-smoothstep(407.,465.,p.y));
      float blur=smoothstep(273.,325.,p.z);
      float strand=sideLook*hair;
      if(part==40){
         p.z+=strand*(-5.5+10.*smoothstep(335.,409.,p.y));
         p.y+=strand*10.;
      }else{
         p.z-=strand*blur*(6.+8.*smoothstep(302.,405.,p.y));
      }
   }
   if(part==36||part==41||part==26||part==5||part==30){
      float n=smoothstep(.48,1.48,theta)*smoothstep(29.,156.,-sign(yaw)*ref.x);
      float here=smoothstep(229.,365.,ref.y)*(1.-smoothstep(633.,846.,ref.y))*n;
      p.z-=here*(part==36?14.:part==5?10.:6.);
   }
   if(part==43){
      float same=smoothstep(18.,94.,-sign(yaw)*ref.x);
      float yawIn=smoothstep(.39,1.53,theta)*same;
      float near=smoothstep(94.,213.,ref.y)*yawIn;
      float lower=smoothstep(396.,664.,ref.y);
      float rail=st.x;
      float profile=115.+13.*(1.-smoothstep(167.,334.,ref.y))+17.*smoothstep(434.,772.,ref.y);
      float back=22.+25.*smoothstep(406.,698.,ref.y);
      float tail=smoothstep(646.,953.,ref.y);
      float z=mix(profile,back,rail)+21.*tail;
      float lead=253.-5.*smoothstep(188.,348.,ref.y)-20.*lower+12.*rail-13.*rail*rail;
      float x=lead+9.*sin(rail*3.14159);
      p.x=mix(p.x,side*x,near*(1.-tail));
      p.z=mix(p.z,z,near*(1.-tail));
      float stay=smoothstep(554.,878.,ref.y);
      p.z-=44.*(1.-near)*(1.-stay);
      p.x-=side*(17.-9.*st.x)*(1.-near);
      p.x+=27.*swing.x*stay;
   }
   if(part==42){
      float look=smoothstep(.18,1.40,theta);
      float root=smoothstep(179.,317.,ref.y);
      float wave=(swing.x*8.)*st.y*st.y;
      float turnIn=smoothstep(49.,187.,ref.y)*look;
      float d=clamp((ref.y-231.)/200.,0.,1.);
      float edge=221.5+21.5*d+13.5*d*d+2.*(1.-smoothstep(.35,.79,d));
      float band=(11.-5.*d)*sin(3.14159*d)+.13;
      float x=99.-10.*d-57.*d*d;
      p.z=mix(p.z,edge+(1.-st.x)*band,root*look);
      p.x=mix(p.x,side*(x+13.*st.x*(1.-d)),turnIn);
      p.y-=look*st.y*st.y*13.;
      p.x+=wave;
      float far=smoothstep(.11,.53,theta)*(1.-smoothstep(.99,1.42,theta))*smoothstep(.1,.7,side*sign(yaw));
      p.x-=side*30.*root*far;p.z-=43.*root*far;
      p.z+=smoothstep(223.,377.,ref.y)*12.*(1.-look);
   }
   if(part==40){
      float radial=smoothstep(.41,1.21,theta)*smoothstep(231.,280.,ref.y);
      float dr=(p.y-331.)*.01;
      float outer=330.1-3.4*dr-33.4*dr*dr-8.*pow(max(dr,0.),2.);
      float w=5.32*(1.-smoothstep(365.,430.,ref.y));
      float three=smoothstep(.35,.82,theta)*(1.-smoothstep(1.17,1.56,theta));
      float tip=smoothstep(324.,416.,ref.y);
      float ink=6.*(1.-smoothstep(265.,314.,ref.y));
      p.z=mix(p.z,outer-st.x*w-ink-35.*three*(1.-.67*tip),radial);
   }
   // The translational lag is measured in WORLD X. A right-facing
   // character therefore moves the hem in local depth, not just across
   // the shoulder plane. Each layer interpolates the same three rails.
   if(form==2||part==6||part==7||part==18||part==19||part==20||part==28||part==29||(part>=35&&part<=39&&part!=36)){
      float lengthY=max(0.,ref.y-414.);
      float root=smoothstep(454.,1180.,ref.y);
      float mid=smoothstep(561.,1283.,ref.y);
      float tip=smoothstep(1014.,1824.,ref.y);
      float outer=part==28?1.22:part==29?.78:part==37?.895:part==38?1.16:part==39?1.31:part==20?1.11:1.;
      float lift=part==28?.55:part==29?1.47:part==37?1.32:part==38?.67:part==39?1.51:1.;
      float layer=part==37?.24:part==38?.62:part==39?.87:.42;
      float chain=mix(flow.x,flow.y,mid);
      float target=mix(chain,flow.z,tip);
      float lag=root*outer*mix(target,chain,.36*layer);
      float bounce=root*flow.w*(.28+.53*tip)*lift;
      float impulse=root*flow.w*sign(turn)*tip*(.18+layer*.89);
      p.xz+=vec2(cos(yaw),sin(yaw))*(lag+impulse);
      p.y+=bounce-.52*lag*lag/max(45.,lengthY);
   }
   if(form==1||form==3){
      float up=1.-smoothstep(.085,1.05,theta);
      float down=smoothstep(250.,423.,ref.y)*(1.-smoothstep(452.,575.,ref.y));
      float front=up*down*smoothstep(149.,256.,ref.z);
      float centre=1.-smoothstep(61.,119.,abs(ref.x+7.));
      p.y-=front*(6.+5.*centre);
      if(part==27){
         p.x+=side*front*(13.+6.*st.y);
         p.y-=front*7.;p.z+=front*9.;
      }
      if(part==8||part==16){
         p.x+=side*front*(part==8?12.:10.);
         p.y-=front*(part==8?7.:3.);
      }
      float temple=smoothstep(69.,126.,abs(ref.x+7.))*(1.-smoothstep(153.,205.,abs(ref.x+7.)));
      float expose=temple*up*smoothstep(234.,356.,ref.y)*(1.-smoothstep(425.,606.,ref.y));
      p.x+=sign(ref.x+7.)*12.*expose*smoothstep(91.,239.,ref.z);
   }
   if(groom.x!=0.||groom.y!=0.||groom.z!=0.||groom.w!=0.){
     if(form==1||form==3){
       // Head space. +Y points down and -X is the character's right.
       // Roots never move. The visible fringe, ink and projected contact
       // shadow all use the same rails.
       float sideMask=1.-smoothstep(-53.,56.,ref.x);
       float band=smoothstep(116.,234.,ref.z)*smoothstep(153.,338.,ref.y);
       float centre=1.-smoothstep(38.,153.,abs(ref.x+18.));
       float temple=sideMask*smoothstep(63.,149.,-ref.x);
       float crown=sideMask*band*(1.-smoothstep(408.,558.,ref.y));
       float push=mix(groom.y,groom.x,centre);
       float tip=part==27||part==8||part==10||part==16?1.203:part==21?.953:1.;
       float top=crown*push*tip;
       p.x-=top*(29.+11.*centre);
       p.y-=top*(23.+8.*centre);
       p.z+=top*(15.+5.*centre);
       float low=smoothstep(382.,777.,ref.y);
       float loose=mix(groom.z,groom.w,low);
       float root=smoothstep(175.,366.,ref.y);
       float catchLock=temple*root*smoothstep(28.,144.,ref.z);
       if(part==43||part==30||part==31||part==32||part==33||part==5||part==14||part==17||part==26)
          catchLock=max(catchLock,temple*root);
       // The hand carries the long face-framing locks outwards, with less
       // vertical lift at the collar. Do not tug on the mass at the nape.
       float fringe=catchLock*(1.-smoothstep(858.,1080.,ref.y))*loose;
       p.x-=fringe*(19.+18.*low);
       p.y-=fringe*(16.-10.*low);
       p.z+=fringe*(7.+9.*low);
     }
   }
   comb=p;
   if(part==7){
      // The inner lip remains under the long outer edge through the turn.
      float gather=smoothstep(400.,646.,ref.y)*(1.-smoothstep(810.,1002.,ref.y));
      p.z+=15.*gather*(1.-smoothstep(.02,.76,st.x));
   }
   vec3 local=vec3(p.x*.00036,.213-p.y*.00036,p.z*.00036-.010);
   // The curl belongs to the head. Test its lower rail against the chest
   // in the actual spine frame after pitch, roll, IK and hair follow-through.
   // This keeps neighbouring vertices connected throughout a bow or recoil.
   bool ribbon=part==43||part==5||part==14||part==17||part==26||part==30||part==31||part==32||part==33||part==13;
   if(ribbon||form==5||part==12||form==2||part==28||part==29||part==35||part==36||part==18||part==6){
     vec3 eye=vec3(0.,1.393,.021);
     // Transform the enlarged head into the same space as the original
     // garment. In profile the shoulder can partially cover a straight
     // lock, so the free tips follow the curved surface of the collar.
     vec3 headScale=vec3(1.033,1.031,1.018);
     vec3 offset=vec3(0.,-.00642,0.);
     vec3 panel=torso*(local*headScale+offset)+eye;
     if(part==35||part==36||part==18||part==6){
       // The four overlapping locks share one curved seam below the ear. Let
       // their depths approach the same shoulder as they meet the fabric.
       // An abrupt difference between them would cut square steps into the
       // collar contour at profile angles.
       float n=smoothstep(.09,.81,abs(turn))*smoothstep(.35,1.01,theta)
              *smoothstep(.018,.049,abs(panel.x));
       // When the head leads the return to the camera, the space between
       // the veil and the ear becomes visible. Unroll their two inside edges
       // around the same arc while keeping the front and back contours free.
       float reentry=smoothstep(.026,.338,abs(turn)-theta)*smoothstep(.22,.78,abs(turn));
       float seam=reentry*smoothstep(432.,658.,ref.y)*(1.-smoothstep(720.,990.,ref.y));
       if(part==36)panel.z-=seam*0.012*st.x*st.x;
       if(part==35)panel.z+=seam*0.004*(1.-st.x)*(1.-st.x);
       n=mix(n,1.,reentry);
       float z=panel.z,reach=smoothstep(-.056,-.033,z)*(1.-smoothstep(.032,.051,z));
       float sit=(1.-smoothstep(1.342,1.398,panel.y))*smoothstep(1.246,1.313,panel.y);
       float lateral=.034+.044*smoothstep(-.030,.041,-z);
       float bend=1.-smoothstep(1.23,1.55,abs(turn));
       float stepEase=part==18?0.57000*bend:part==6?0.52000*bend:1.;
       lateral+=bend*mix(0.01000,0.01400,smoothstep(-.020,.011,z));
       panel.x=mix(panel.x,sign(panel.x)*lateral,stepEase*reach*n*sit);
     }else if(ribbon){
       float h=panel.y;
       // Let the visible lock slide out over the nearer shoulder as the
       // thorax turns. The far lock stays under the jaw in a different
       // depth plane. All corrections are continuous with head lead.
       float near=smoothstep(.68,1.41,abs(turn))*smoothstep(.38,1.24,theta)
                 *smoothstep(28.,83.,-sign(yaw)*ref.x);
       float root=smoothstep(431.,825.,ref.y);
       float falloff=smoothstep(.48,.99,st.y);
       float edge=mix(st.x,.52,smoothstep(.77,1.,st.y));
       float row=(part==43||part==30||part==5)?edge:part==31?.84:part==33?.32:.6;
       float meadow=.098+.012*row+.004*float(part==31||part==33);
       panel.x=mix(panel.x,side*meadow,near*root*.965);
       float x=abs(panel.x);
       float slope=smoothstep(.00,.104,1.388-h);
       float fall=smoothstep(.00,.098,1.307-h);
       float front=.052+.038*slope+.020*fall;
       float sidewall=(.62+.18*smoothstep(.077,.126,x))*max(.0,x-.046);
       front-=sidewall;
       front+=.001*smoothstep(.041,.080,x);
       float shoulder=.038+.006*smoothstep(1.246,1.342,h)+.0075*(1.-row);
       front=mix(front,shoulder,near*root);
       float weight=smoothstep(455.,742.,ref.y);
       float contact=smoothstep(.0,.104,1.443-h)*(1.-smoothstep(.128,.187,x));
       float a=(part==43||part==30||part==5)?1.-edge:part==32||part==31?.95:.33;
       float clearance=.003+.0085*a+.0025*wardrobe;
       // The last few edge vertices should meet in one point. Remove
       // a small cross-section displacement introduced on the way down.
       if(part==30||part==5)panel.z-=.0036*(st.x-.5)*falloff;
       panel.z-=near*root*.008;
       float inward=smoothstep(.53,1.27,theta)*smoothstep(39.,130.,sign(yaw)*ref.x);
       float orbit=smoothstep(534.,829.,ref.y);
       panel.z-=inward*orbit*.016;
       // Several fine locks share the collar contact. Their leading edge
       // is tucked below the opposing lock as it falls away in profile.
       if(part==31||part==32||part==33||part==17)panel.z-=inward*orbit*.007;
       panel.z-=inward*smoothstep(644.,835.,ref.y)*.007;
       if(part==30||part==5){
         float curtain=smoothstep(526.,749.,ref.y);
         float trail=(.5-edge)*.012*curtain;
         panel.z+=near*trail;
       }
       float dist=front+clearance-panel.z;
       float lift=.5*(dist+sqrt(dist*dist+.000024));
       panel.z+=lift*weight*contact;
       // Let the temporal lock make one soft arc toward the lapel.
       float low=smoothstep(425.,706.,ref.y);
       float crest=.022+.031*low+.007*(1.-row);
       float guide=near*smoothstep(314.,498.,ref.y)*(1.-smoothstep(688.,887.,ref.y));
       panel.z=mix(panel.z,crest,guide*.45);
       panel.x+=side*.0038*contact*weight;
       float brush=smoothstep(.57,.98,st.y);
       panel.z+=brush*(part==31?.004:part==33?.008:part==32?.002:part==30?.0005:.0);
       panel.z+=near*root*(.002*sin(clockPhase+.4*side+st.y*1.2)*speed+.008*swing.z);
     }else if(form==5||part==12){
       float v=smoothstep(604.,813.,ref.y);
       // In a full turn the curl slides toward the side seam. This keeps
       // its leading edge draped over the shoulder instead of hanging
       // free in front of the blouse. Arc length is taken up by the tip.
       float sidePose=smoothstep(.24,1.49,abs(turn))*smoothstep(.17,1.16,theta);
       float below=smoothstep(415.,788.,ref.y);
       float lateral=sidePose*below;
       float curl=smoothstep(795.,937.,ref.y)*(1.-smoothstep(945.,1087.,ref.y));
       float tail=smoothstep(977.,1117.,ref.y)*(1.-smoothstep(1108.,1261.,ref.y));
       float fan=(1.-smoothstep(1030.,1238.,ref.y))*smoothstep(429.,679.,ref.y);
       float edge=part==12?.938:st.x;
       float fold=(.53-edge)*fan;
       float wrap=.102-.006*curl+.002*tail+.009*fold;
       float forward=.043+.012*curl+.004*tail+.031*fold+.006*wardrobe;
       forward+=.008*smoothstep(738.,891.,ref.y)+.008*swing.y+.005*swing.z;
       float enter=smoothstep(403.,778.,ref.y);
       panel.x=mix(panel.x,wrap+.006*swing.w,lateral*.91);
       float here=mix(-.017,forward,enter);
       panel.z=mix(panel.z,here,sidePose*smoothstep(426.,677.,ref.y)*.944);
       // The narrow end sweeps from the collar to the top pocket.
       float mid=1.-smoothstep(1.224,1.34,panel.y);
       float coat=.078+.034*mid;
       float bodice=.081+.047*mid-.032*(1.-smoothstep(1.049,1.18,panel.y));
       float radius=mix(.136,.126,wardrobe);
       float x1=abs(panel.x);
       float sidewall=sqrt(max(.05,1.-.82*pow(x1/radius,2.)));
       float surface=mix(coat,bodice,wardrobe)*sidewall+.006;
       float cloth=.047+.007*wardrobe+.010*smoothstep(742.,971.,ref.y);
       surface=mix(surface,cloth,lateral);
       float separate=(.52-edge)*(.022+.010*curl)*fan;
       surface+=lateral*separate;
       float slack=surface-panel.z;
       float correction=.5*(slack+sqrt(slack*slack+.000018));
       // Keep the depth correction continuous across the cross-section.
       if(part==12)v*=smoothstep(593.,747.,ref.y);
       panel.z+=v*correction;
       panel.z+=lateral*(.003*curl-.010*tail)*fan;
       // The ochre sleeve starts higher than the white coat pocket.
       // Clear it with the tail, keeping its broadest section on the lapel.
       float sleeve=smoothstep(853.,1092.,ref.y);
       float nearSide=1.-smoothstep(-.33,.0,turn);
       float slack2=wardrobe*(.018+.024*sleeve)*sleeve;
       panel.z+=lateral*nearSide*(slack2+.004*cos(ref.y*.009));
       panel.x-=lateral*nearSide*sleeve*.0066*wardrobe;
       panel.z-=(1.-nearSide)*sidePose*.003*sleeve;
       panel.y-=lateral*smoothstep(749.,1208.,ref.y)*.002;
       panel.x+=v*.0024*sin(clockPhase+ref.y*.008)*speed;
     }else{
       float extent=smoothstep(584.,960.,ref.y);
       float wall=-.089-.031*(1.-smoothstep(.98,1.205,panel.y));
       panel.z-=extent*max(0.,panel.z-wall)*(1.-smoothstep(.086,.141,abs(panel.x)));
     }
     vec3 corrected=((panel-eye)*torso-offset)/headScale;
     float blending=part==43?smoothstep(523.,776.,ref.y):1.;
     local=mix(local,corrected,blending);
   }
   vec4 view=modelViewMatrix*vec4(local,1.);
   norm=normalize(normalMatrix*normal);
   view.xyz+=norm*stroke*.00036;
   gl_Position=projectionMatrix*view;
}
