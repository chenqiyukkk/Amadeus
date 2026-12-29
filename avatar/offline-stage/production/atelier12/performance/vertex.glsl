varying vec3 ref,comb,norm;
varying vec2 st;
attribute vec3 keyed;
uniform float yaw,turn,stroke,wardrobe,around,clockPhase,side,speed;
uniform mat3 torso;
uniform vec4 swing,flow,groom;
uniform int part,form;
void main(){
 ref=position;st=uv;vec3 p=keyed;
 // register cel paint on the surface before adding inertial lag
 comb=p;
 float theta=abs(yaw);
 if(form==1||form==2||form==3||form==5){
    bool curl=form==5||part==12;
    bool tail=form==2||part==6||part==7||part==18||part==19||part==20||part==28||part==29||(part>=35&&part<=39)||part==45;
    bool temple=part==5||part==13||part==14||part==17||part==26||part==30||part==31||part==32||part==33||part==43||part==46;
    float v=smoothstep(temple?484.:357.,curl?1150.:tail?1492.:947.,ref.y);
    float mid=smoothstep(388.,890.,ref.y),low=smoothstep(762.,1635.,ref.y);
    float wave=sin(.0067*ref.y+side*1.7+float(part)*.135);
    float chain=mix(mix(flow.x,flow.y,mid),flow.z,low);
    float amount=mix(swing.x,mix(swing.y,swing.z,low),mid);
    float arc=atan(sin(turn-yaw),cos(turn-yaw));
    // The root stays on the head. Down the shaft the bind shifts to
    // the chest. Unlike yaw subtraction, this is continuous at +pi.
    float follow=smoothstep(temple?492.:351.,tail?844.:790.,ref.y);
    float beta=arc*follow*(curl?.98:tail?.79:.72)+amount*v*(tail?.47:.25);
    p.xz=mat2(cos(beta),-sin(beta),sin(beta),cos(beta))*p.xz;
    float sway=chain*(tail?.96:curl?.59:.43)*(1.+.125*wave)+amount*94.;
    p.x+=v*sway;
    p.z+=v*wave*amount*24.;
    p.y-=v*(sway*sway)/max(174.,2.*(ref.y-304.));
    if(groom.x>0.&&side<0.){
       float grip=smoothstep(131.,330.,ref.y)*(1.-smoothstep(645.,940.,ref.y));
       p.x-=grip*mix(groom.x,groom.y,st.x)*34.;
       p.y-=grip*groom.z*24.;p.z+=grip*groom.w*9.;
    }
    // Keep the hanging locks clear of the fabric throughout a head lead.
    if(tail||curl||part==43||part==30||part==46||part==5||part==33){
      vec3 size=vec3(1.033,1.031,1.018);
      vec3 eye=vec3(0.,1.393,.021);
      vec3 offset=vec3(0.,.00258,0.);
      vec3 panel=torso*(vec3(p.x*.00036,.213-p.y*.00036,p.z*.00036-.010)*size+offset)+eye;
      float gap=smoothstep(586.,955.,ref.y);
      float width=abs(panel.x);
      if(tail){
        float f=gap*(1.-smoothstep(.074,.125,width));
        float shell=-.088-.034*(1.-smoothstep(.99,1.27,panel.y));
        // Stagger the mantle and its underlocks. A shared clamp gave
        // nearly coincident triangles and dark zipper-like pinholes.
        float pile=part==3?.0068:(part==35||part==6)?.0001:part==36?.0011:.0024;
        shell-=pile;
        float dz=panel.z-shell;
        panel.z-=.5*f*(dz+sqrt(dz*dz+.000016));
      }else{
        float f=smoothstep(curl?544.:748.,curl?858.:965.,ref.y)*(1.-smoothstep(.118,.165,width));
        float chest=.057+.081*(1.-smoothstep(1.198,1.325,panel.y))-.046*(1.-smoothstep(1.074,1.182,panel.y));
        float wall=chest*sqrt(max(.018,1.-.85*pow(width/.135,2.)))+.004+.0035*st.x;
        if(curl){
          float edge=part==12?.94:st.x;
          // Alternate from side arcs to a fine tapered tip. In a profile
          // the front face of the pocket is a few mm above the cloth.
          float sigma=smoothstep(.65,1.48,theta)*(1.-smoothstep(1.93,2.66,theta));
          float span=smoothstep(550.,790.,ref.y)*(1.-smoothstep(1106.,1248.,ref.y));
          wall+=sigma*span*(.0015+.012*(1.-edge));
          // On the rear three-quarter the outer edge could float away
          // from the chest as the diagonal strand reached its tip.
          float seat=smoothstep(1.59,2.08,theta)*(1.-smoothstep(2.41,2.93,theta));
          panel.z-=.019*seat*smoothstep(678.,1096.,ref.y);
          panel.x-=.008*seat*smoothstep(864.,1120.,ref.y);
        }
        // Put the strand above the pocket piping in the last quarter-turn.
        if(curl)panel.x+=.006*smoothstep(535.,774.,ref.y)*(1.-smoothstep(937.,1100.,ref.y))*smoothstep(.92,1.46,theta)*(1.-smoothstep(1.88,2.37,theta));
        // Seat the tip as it goes behind the far shoulder; this must use
        // chest facing because the head leads by up to half a beat.
        float backTurn=smoothstep(1.72,2.23,abs(turn));
        if(curl){
          float seated=backTurn*smoothstep(698.,985.,ref.y);
          panel.z-=.018*seated;
          wall-=.023*seated;
        }
        float correction=wall-panel.z;
        panel.z+=.5*f*(curl?1.:(.24+.76*smoothstep(.004,.115,abs(arc))))*(correction+sqrt(correction*correction+.000012));
      }
      vec3 q=((panel-eye)*torso-offset)/size;
      p=vec3(q.x,.213-q.y,q.z+.010)/.00036;
    }
 }
 vec3 local=vec3(p.x*.00036,.213-p.y*.00036,p.z*.00036-.010);
 vec4 view=modelViewMatrix*vec4(local,1.);
 norm=normalize(normalMatrix*normal);
 float nose=(1.-smoothstep(15.,39.,abs(ref.x)))*smoothstep(416.,443.,ref.y)*(1.-smoothstep(488.,524.,ref.y));
 float edgeWidth=form==0?1.-nose*(1.-smoothstep(.81,1.024,theta)):1.;
 view.xyz+=norm*stroke*.00036*edgeWidth;
 gl_Position=projectionMatrix*view;
}
