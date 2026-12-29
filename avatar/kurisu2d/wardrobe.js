// Classic outfit for the existing front skeleton. The neck, shoulders,
// elbow pivots and wrist planes are all in portrait/front.png coordinates.
// The design and separate stocking/boot cels come from art/jacket.png.
// No action state is stored here; both outfits share the same hand clock.
(() => {
  'use strict';
  const edge = '#291e22', crease = '#604a3a', trim = '#292329';
  const path = d => typeof d==='string' ? new Path2D(d) : d;
  function draw(g, d, fill, width=0, color=edge) {
    const shape=path(d);
    if(fill) { g.fillStyle=fill; g.fill(shape); }
    if(width) { g.lineWidth=width; g.strokeStyle=color; g.stroke(shape); }
  }
  function shade(g,x,y,u,v,...colors) {
    const ramp=g.createLinearGradient(x,y,u,v);
    colors.forEach((color,i)=>ramp.addColorStop(i/(colors.length-1),color));
    return ramp;
  }
  function inside(g,d,paint) {
    g.save();g.clip(path(d));paint();g.restore();
  }
  function opposite(g,paint) {
    g.save();g.translate(1032,0);g.scale(-1,1);paint(g);g.restore();
  }
  // Rasterise the detailed flat cels once. Moving limbs only transform the
  // appropriate local cel and regenerate the fabric between its two joints.
  function bake(x,y,w,h,paint) {
    const tile=document.createElement('canvas');
    tile.width=w;tile.height=h;
    const g=tile.getContext('2d',{willReadFrequently:true});
    g.translate(-x,-y);g.lineJoin=g.lineCap='round';
    paint(g);
    return c=>c.drawImage(tile,x,y);
  }

  // The leftmost figure on the turnaround is printed on white. Separate
  // each leg above the jacket hem, then remove the matte on the exposed
  // contour only. Keep the metal zipper and its specular highlights intact.
  function stocking(sheet,right) {
    const x=right?290:194, y=450, w=92, h=563;
    const src=document.createElement('canvas');
    src.width=w;src.height=h;
    const g=src.getContext('2d',{willReadFrequently:true});
    g.translate(-x,-y);
    const hip=right?
      'M295 450H365Q368 496 360 559C356 594 351 630 353 656C355 678 371 717 369 751C370 783 359 838 360 900L345 911L334 900Q335 877 332 850C328 816 322 763 322 733C322 690 313 681 313 645C312 596 298 519 295 450Z':
      'M213 450H282Q278 512 270 567C265 606 262 630 261 652C260 685 253 686 252 728C252 763 246 801 244 840Q241 882 242 900L230 911L217 900Q216 868 212 833C209 797 204 763 207 737C209 703 223 676 223 649C223 622 217 569 214 537Q210 482 213 450Z';
    g.drawImage(sheet,x,y,w,h,x,y,w,h);
    const data=g.getImageData(0,0,w,h), d=data.data;
    const bootX=right?347.2:229.5;
    for(let j=519-y;j<h;j++) for(let i=0;i<w;i++) {
      const k=4*(w*j+i), light=Math.min(d[k],d[k+1],d[k+2]);
      if(!d[k+3] || light<=69 || (j+y>902&&j+y<980&&Math.abs(x+i-bootX)<5))continue;
      if(light>238) { d[k+3]=0;continue; }
      const alpha=(255-light)/215;
      for(let q=k;q<k+3;q++)d[q]=255-(255-d[q])/alpha;
      d[k+3]=Math.round(255*alpha);
    }
    g.putImageData(data,0,0);
    // Keep the same toe contact points as the lab shoes (and the host
    // anchors). A gradual taper towards the calves changes the stance
    // without moving the bent-knee shade or shearing the zipper.
    const sole=right?4304:4316, center=right?674:352;
    const sy=(sole-1934)/(1009-456), sx=4.13;
    return c=>{
      c.save();c.translate(center,sole);c.scale(sx,sy);c.translate(-bootX,-1009);
      const shear=right?-.047:.047;
      c.save();
      c.transform(1,0,shear,1,-887*shear,0);
      // The small turnaround preserves the original material and knee
      // shadows. Redraw the contours at portrait resolution so vertical
      // edges stay smooth on a tall or high-DPI monitor.
      draw(c,hip,'#392f30');
      inside(c,hip,()=>{
        c.drawImage(src,0,0,w,442,x,y,w,442);
        c.fillStyle=shade(c,x,873,x,891,'#392e2e00','#382c2d');c.fillRect(x,873,w,39);
      });
      draw(c,hip,null,.84,'#20191c');
      c.restore();
      c.translate(bootX,0);
      const boot='M-12.6 888Q-20 888 -20.4 895L-30.1 938Q-30.7 942 -25.4 950L-23.6 950L-16.4 931L-16.6 959Q-17.3 974 -21 983Q-24.8 991 -22.3 1004Q-21.8 1008 0 1008.65Q21.7 1008 22.1 1004Q24.7 992 21.4 983Q17.8 972 17.2 959L16.9 932L23.8 950H25.6Q30.8 941 30.1 937L20.5 895Q19.7 888 12.7 888L12.6 897Q3 899 0 907Q-3 899 -12.6 897Z';
      draw(c,boot,'#2f2524');
      inside(c,boot,()=>{
        c.drawImage(src,0,437,w,h-437,x-bootX,887,w,h-437);
        draw(c,'M-24 997Q0 1004 24 997L22 1006Q0 1013 -23 1006Z','#201a1a');
        draw(c,'M-24 1002Q0 1007 24 1002',null,.72,'#453636');
        draw(c,'M-16 931L-9 906Q-5 904 -1 913L-3 910Q-9 907 -16 931ZM17 932L10 908Q6 902 2 913Q6 901 10 904Z','#191415');
        draw(c,'M-18 889L-26 932L-17 908L-10 902Z','#60493d48');
        draw(c,'M-15 977Q-3 969 12 978Q2 970 -15 977Z','#151113');
        draw(c,'M-18 987Q-3 981 17 987L10 981Q-6 977 -18 987Z','#72564c40');
        draw(c,'M-1.7 911H1.7V970H-1.7Z','#30292b',.6,'#171416');
        for(let j=921;j<=969;j+=1.55)
          draw(c,'M-1.3 '+j+'l2.6 -.3',null,.58,'#aeaaa4');
        draw(c,'M-2 910L-1.4 919L1.7 919L2.1 910Z','#827975',.7);
        draw(c,'M-1.1 911L-.5 916H.7L1.3 911Z','#312829');
        draw(c,'M-1.1 917H1.2',null,.6,'#e1d7cf');
      });
      draw(c,boot,null,.87,'#171214');
      c.restore();
    };
  }
  function lowerBody(g,legs) {
    // Inner lining visible between the thighs, before the near panels.
    draw(g,'M226 1274L807 1274L910 2227Q731 2218 516 2220Q304 2219 117 2227Z',
      shade(g,360,1644,373,2180,'#211b1d','#2b1f1b','#645142'),3);
    draw(g,'M124 2168Q521 2147 905 2168L907 2260Q531 2244 123 2260Z','#aca6a7',3);
    draw(g,'M123 2204Q510 2184 908 2204L909 2231Q518 2212 121 2231Z',trim);
    legs.forEach(paint=>paint(g));
    // Curved, separately turned hems cast onto each stocking.
    function hem(c) {
      draw(c,'M192 1866Q310 1898 500 1893L504 1969Q358 1990 194 1950Z',
        shade(c,220,1862,220,1970,'#1a181e','#28272d','#1a191e'),3.2,'#110f15');
      draw(c,'M195 1950Q346 1986 485 1971L480 1996Q356 2006 199 1979Z','#21191c88');
      draw(c,'M219 1947Q358 1971 481 1962',null,1.8,'#49434a');
      draw(c,'M213 1892L259 1901L244 1953L211 1945Z','#53515a44');
    }
    hem(g);opposite(g,hem);
    const shorts='M252 1580Q516 1617 780 1580Q833 1732 837 1881Q707 1922 573 1916L516 1897L463 1916Q314 1921 195 1881Q204 1723 252 1580Z';
    draw(g,shorts,shade(g,206,1704,829,1704,'#1a1920','#302e35','#222127','#2c2b30','#19191f'),3.5,'#141018');
    inside(g,shorts,()=>{
      function drape(c) {
        draw(c,'M242 1710L291 1714Q262 1788 264 1837L247 1833L246 1880L223 1870Z','#46454f');
        draw(c,'M228 1807L260 1720L241 1809L229 1837Z','#625f674f');
        draw(c,'M276 1803Q347 1851 515 1861L515 1916L377 1896L325 1878L380 1882Q311 1852 276 1803Z','#141419');
        draw(c,'M337 1832Q400 1850 484 1849Q421 1858 337 1832Z','#47465066');
        draw(c,'M303 1684Q301 1753 223 1766',null,2,'#141318');
        draw(c,'M310 1685Q307 1758 228 1772',null,1.35,'#443f47');
      }
      drape(g);opposite(g,drape);
      draw(g,'M497 1676Q498 1769 501 1843Q516 1888 537 1834L538 1681Z','#29272c',2.6,'#131115');
      draw(g,'M514 1703L512 1859L518 1905',null,2,'#17151a');
      draw(g,'M236 1634Q514 1691 800 1634L817 1703Q524 1761 213 1702Z','#110e1799');
    });
    draw(g,'M246 1597Q510 1630 786 1597L807 1685Q509 1731 225 1685Z',
      shade(g,242,1656,805,1656,'#979298','#e5e1dd','#fffcf2','#e2dfdc','#9e999c'),3);
    function loop(c) {
      draw(c,'M354 1611L381 1614L375 1705L347 1701Z','#19171d',2);
      draw(c,'M358 1625L351 1692',null,3,'#4f4d55');
    }
    loop(g);opposite(g,loop);
    draw(g,'M467 1621H565Q576 1621 576 1633V1699Q576 1710 565 1710H467Q456 1710 456 1699V1633Q456 1621 467 1621Z',
      shade(g,466,1620,565,1712,'#e1ce93','#bda467','#78603e'),3);
    draw(g,'M463 1630H568V1701H463Z',shade(g,462,1646,565,1689,'#f3e5b3','#ceba81','#d9c78e'),2,'#806a43');
    draw(g,'M473 1636H535L472 1659Z','#fff4d47f');
  }

  function panel(g) {
    // The jacket is worn below the shoulders. The lining and ribbing
    // continue down both sides even when a raised elbow uncovers the hip.
    const shell='M231 1047Q232 1352 162 1630Q101 1857 74 2139L82 2244Q91 2316 180 2336Q175 2102 207 1900Q244 1685 341 1320L320 1105Z';
    draw(g,shell,shade(g,127,1544,303,1580,'#9d8061','#bca17d','#a38564','#76614d'),3.6);
    inside(g,shell,()=>{
      draw(g,'M215 1121L324 1175L263 1353Q284 1450 216 1629L202 1549Q159 1693 152 1801L138 1829L140 1558Z','#6c5642');
      draw(g,'M322 1156Q259 1422 238 1538L181 1815Q156 1970 152 2112L211 2176L329 1642L354 1242Z','#664f3b');
      draw(g,'M306 1266C249 1555 159 1810 173 2136',null,5,'#403127');
      draw(g,'M156 1796Q109 1960 96 2052L124 1918L144 1912Z','#cfb38988');
      draw(g,'M77 2106Q98 2157 185 2166L194 2343L75 2356Z',
        shade(g,99,2126,186,2302,'#faf6ed','#dad6d2','#eee9e6'),3);
      draw(g,'M68 2172Q102 2226 184 2232L190 2271Q114 2262 68 2211Z',trim,3);
      draw(g,'M81 2128Q108 2176 177 2184',null,2,'#938b86');
      draw(g,'M155 2186L158 2328',null,2,'#817772');
    });
    draw(g,'M239 1415Q199 1666 165 1749',null,2,crease);
  }

  function backHair(g,front) {
    // Preserve the long loose hair from the portrait. The original coat
    // is cropped away below the shirt's shoulder seam.
    draw(g,'M354 475H669L669 735H354Z','#321813');
    g.drawImage(front,404,604,44,38,373,502,78,137);
    g.drawImage(front,595,599,36,40,588,497,61,142);
    inside(g,'M379 630H648V681H860V834H205V680H379Z',
      ()=>g.drawImage(front,200,630,664,208,200,630,664,208));
    draw(g,'M446 542H592Q584 616 584 650L584 683H455L455 650Q453 595 446 542Z','#241411');
    draw(g,'M448 542H590Q583 616 583 648L583 682H457L457 648Q455 595 448 542Z','#b7978c');
  }
  function shirt(g) {
    const base='M446 662Q394 724 329 741L215 790Q170 807 161 835L204 966L264 1018Q266 1112 292 1204L322 1363Q337 1412 288 1497L251 1563L246 1608Q517 1650 786 1608L781 1563L744 1497Q697 1411 712 1363L740 1204Q766 1112 768 1018L828 966L871 835Q861 808 817 790L703 741Q638 724 586 662Z';
    draw(g,base,shade(g,264,952,770,957,'#dedde5','#efeff5','#f6f5f8','#ebeaf0','#dddae3'),2.8);
    inside(g,base,()=>{
      // Soft triangular bands of ambient shadow, with crisp folds on top.
      function folds(c) {
        draw(c,'M212 899L251 945Q247 898 265 872L275 966L295 913L281 1018L280 1100L312 1251L286 1247L207 1147Z','#abaab7');
        draw(c,'M241 1023L310 1029L322 1215L335 1309L361 1393L317 1341L274 1240Z','#c4c2ce');
        draw(c,'M266 1063Q350 995 496 1084L496 1142Q425 1255 383 1277Q333 1266 275 1162Z',
          shade(c,361,1029,388,1252,'#aaa8b6','#b1aebc','#bcb9c5'));
        draw(c,'M277 1147Q299 1264 330 1345L333 1414L309 1459L316 1371L270 1247Z','#9996a4');
        draw(c,'M488 1116L436 1307L437 1248L390 1283Z','#bbb8c4');
        draw(c,'M365 1514Q422 1541 514 1542L511 1587Q447 1572 365 1514Z','#b3b1c0');
        draw(c,'M237 1554Q314 1584 412 1615L481 1639L298 1626Z','#aaa8b7');
        draw(c,'M279 1584L338 1570L315 1568L277 1543L408 1608Z','#c2c0ca');
        draw(c,'M277 1561Q333 1584 393 1602',null,2,'#797783');
      }
      folds(g);opposite(g,folds);
      draw(g,'M374 755Q423 780 501 845L549 849Q602 802 659 765L607 849L563 930L524 992L462 888Z','#c3c1cb');
      draw(g,'M475 860L461 799L519 861L545 863L511 973Z','#a5a2ae');
      draw(g,'M602 814L550 949L593 886L579 896Z','#efedf3');
      draw(g,'M567 1132Q600 1254 630 1363L607 1307L555 1241Z','#aaa7b6');
      draw(g,'M512 1330L511 1625',null,2,'#a19eac');
      draw(g,'M518 1307V1628',null,3,'#fffdf8');
      // Breast pocket, matching the double blue-gray piping on the collar.
      draw(g,'M588 983Q648 978 717 986L713 1101L660 1141L590 1102Z',
        shade(g,630,985,630,1131,'#eeeef5','#e4e3eb','#b5b3bf'),2.2,'#777381');
      draw(g,'M588 984Q650 979 718 987L718 1020Q652 1014 587 1017Z','#f5f4f9',2.2);
      draw(g,'M588 1000Q645 995 717 1003L717 1016Q656 1009 588 1013Z','#494774');
      draw(g,'M589 1089L590 1103L660 1140L713 1100V1061Q650 1034 589 1075Z','#afacb9');
    });
  }
  function collar(g) {
    draw(g,'M452 633L506 659L530 659L585 634L621 767L555 829H479L416 767Z',
      shade(g,473,666,481,824,'#928f9f','#b3b3c0','#777487'),2.8);
    draw(g,'M477 669L558 669L557 728L478 728Z','#454467',2.5);
    draw(g,'M488 678L546 678L546 713L488 713Z','#8e8ca3');
    draw(g,'M517 681a14 14 0 1 1-1 0Z','#d4c491',3);
    draw(g,'M509 687L522 685L514 692L509 695Z','#fff2ca');
    draw(g,'M459 731L490 727L521 804L549 726L580 731L554 801L539 848H494L473 795Z',
      shade(g,460,750,592,775,'#8c1828','#be323b','#701823'),2.8);
    function tip(c) {
      draw(c,'M451 628Q431 629 431 674Q426 718 386 743L436 835L482 775L495 654Q475 650 451 628Z',
        shade(c,427,642,431,816,'#9593a3','#b9b9c7','#e1e1eb'),3);
      draw(c,'M386 744L436 820Q466 788 474 767L485 655L496 655L483 779L436 838Z','#42446a',2);
      draw(c,'M391 740L438 810L460 780L434 798Z','#f2f1f7');
    }
    tip(g);opposite(g,tip);
    draw(g,'M483 844Q512 823 551 843L535 907Q516 918 497 906Z',
      shade(g,491,836,545,868,'#741824','#be343c','#851523'),3);
    draw(g,'M490 848Q508 845 525 851L503 856L500 882Z','#cf4a4a66');
    draw(g,'M500 901Q513 892 537 900L536 908L496 907Z','#541225');
  }
  function tie(g) {
    draw(g,'M505 895Q486 1041 477 1216L473 1535L520 1617L581 1530Q569 1193 546 904Z','#594a5e42');
    const blade='M497 900Q516 888 535 900Q552 1077 557 1234L565 1532L515 1613L467 1532L475 1238Q477 1107 497 900Z';
    draw(g,blade,shade(g,476,1030,565,1350,'#b22a32','#9c242b','#6c1b29','#511722'),2.8);
    inside(g,blade,()=>{
      draw(g,'M477 1108Q504 1022 555 1080L572 1613H458Z',
        shade(g,481,1110,553,1493,'#7d1b2a','#611724','#5b1721'));
      draw(g,'M484 1295L492 1075L505 904L508 914L497 1226L485 1524L516 1604L472 1535Z','#a52934');
      draw(g,'M517 895L536 897L525 1002L517 949L511 983Z','#5d1624');
      draw(g,'M536 901L567 1089L549 1443L539 1184L545 1117Z','#44122299');
      draw(g,'M487 1542L514 1587L561 1530L515 1611Z','#50131d');
    });
  }

  function bicep(g) {
    const body='M98 1148Q73 1190 76 1243Q79 1297 74 1332Q86 1380 84 1447L86 1491Q184 1557 267 1481L264 1400Q277 1347 269 1279L269 1152Z';
    draw(g,body,shade(g,74,1349,277,1349,'#9b805e','#ba9e79','#af906e','#8a6d50'),3);
    inside(g,body,()=>{
      draw(g,'M72 1175L145 1186L121 1211L106 1216L78 1275Z','#7d6045');
      draw(g,'M201 1173L217 1181Q151 1320 65 1398L70 1359Q145 1282 201 1173Z','#6e573f');
      draw(g,'M226 1191L268 1194Q247 1284 256 1331L273 1273L265 1559L211 1510Q242 1334 226 1191Z','#685138');
      draw(g,'M176 1192L192 1198L126 1284L139 1252Z','#d2b38c99');
      draw(g,'M76 1207L108 1166L99 1244L75 1298Z','#c4a880');
      draw(g,'M86 1182Q175 1189 251 1220L289 1187L112 1124Z','#48342766');
    });
    // The loose rolled shoulder and belt rotate together above the elbow.
    const roll='M97 1126Q42 1060 76 1002Q107 954 103 925Q108 893 141 896Q217 926 277 1012L275 1135L261 1167Q184 1136 97 1126Z';
    draw(g,roll,shade(g,89,973,263,1124,'#bca17a','#bd9e75','#ac906e','#886b50'),3.3);
    inside(g,roll,()=>{
      draw(g,'M65 1074Q102 1087 138 1086Q180 1081 231 1112L175 1036L152 1003Q231 1047 276 1102L280 1152L257 1174L117 1148Z','#694f38');
      draw(g,'M214 1051L259 1086L275 1121L251 1112Z','#b38d66');
      draw(g,'M116 906Q164 905 249 994L223 980L154 933L161 944Z','#dbbf9688');
      draw(g,'M91 1105L126 1099L179 1119L212 1130L150 1133Z','#897052');
    });
    draw(g,'M93 1113Q180 1119 269 1146L263 1196Q185 1178 93 1168Q87 1140 93 1113Z',
      shade(g,109,1137,272,1168,'#211a18','#39302c','#191615'),3);
    draw(g,'M95 1122L164 1130L253 1152',null,2,'#64574c');
    draw(g,'M118 1117L155 1121Q162 1122 162 1129L158 1163Q157 1169 151 1169L115 1165Q108 1164 109 1157L112 1125Q113 1117 118 1117Z',
      shade(g,137,1119,135,1169,'#e1dcd1','#858585','#c6c3c0'),2.5);
    draw(g,'M119 1124L155 1128L151 1162L115 1158Z','#2e2928',1.8);
    draw(g,'M139 1142L161 1145',null,3.5,'#b9b6ad');
  }

  function makeUpper() {
    const layer=bake(42,876,252,686,bicep);
    return function upper(g,x,y,flex) {
      // Model the white sleeve between a fixed shoulder and the moving
      // rim. The lower seam stays tucked under the brown shoulder fold.
      const dx=x-174,dy=y-836,angle=Math.atan2(-dx,dy);
      const span=Math.hypot(dx,dy)/628;
      const point=(a,b)=>[174+(a-174)*Math.cos(angle)+(b-836)*dx/628,
        836+(a-174)*Math.sin(angle)+(b-836)*dy/628];
      const [s,t]=point(117,935),[u,v]=point(257,1074);
      const [f,k]=point(243,1174);
      // A narrow gusset bridges the displaced sleeve to the armhole when
      // the elbow points away from the ribs, especially on hands-on-hips.
      const underarm='M'+f+' '+k+'Q183 1075 226 1226';
      const seam=230+.17*dx;
      const wing=underarm+'Q232 1231 249 1219Q269 1198 277 1134Q270 1051 264 1016Q'+seam+' 1039 '+u+' '+(v-9)+'Z';
      draw(g,wing,shade(g,f,k,269,1125,'#72583f','#ab8d69','#866949'));
      draw(g,underarm,null,2.3);
      inside(g,wing,()=>{
        draw(g,'M'+f+' '+k+'Q152 1082 241 1091L176 1103L232 1120Q239 1148 247 1165L201 1146V1233H-4Z','#644c36');
        draw(g,'M247 1096L259 1127L269 1189L237 1168Z','#bea077');
        draw(g,'M252 1055Q203 1080 178 1082Q224 1084 247 1072Z','#d0b28c');
        draw(g,'M194 1159Q225 1150 260 1139L265 1234H190Z',shade(g,225,1155,228,1210,'#6c564200','#6c5642'));
      });
      const sleeve=new Path2D();
      sleeve.moveTo(164,829);sleeve.quadraticCurveTo(150,831,s,t);
      sleeve.lineTo(u,v);
      sleeve.quadraticCurveTo(seam,1049,261,1022);
      sleeve.quadraticCurveTo(266,1017,261,1010);
      sleeve.quadraticCurveTo(209,954,164,829);
      draw(g,sleeve,shade(g,134,862,238,970,'#f4f3f7','#dddce3','#b8b6c3'),2.5);
      inside(g,sleeve,()=>{
        draw(g,'M159 853L192 1012L208 973L207 955L222 989L243 988L229 950Z','#a5a2af');
      });
      g.save();g.translate(174,836);g.rotate(angle);g.scale(1,span);g.translate(-174,-836);
      layer(g);
      if(flex>.001) {
        g.globalAlpha*=.6*flex;
        draw(g,'M82 1391Q158 1454 241 1418L200 1460L259 1455L261 1487Q167 1546 90 1498Z','#674f3c');
      }
      g.restore();
    };
  }
  function forearm(g,len,fold,angle) {
    // Length is a projection, sometimes less than half the relaxed span.
    // Keep the cuff depth and rounded elbow cap independent of this scale.
    const near=-Math.cos(angle), r=Math.max(115,len-74);
    const inner='M-73 66Q-91 78 -90 100C-89 '+(84+r*.25)+' -101 '+(len-r*.29)+' -90 '+(len-24);
    const middle='Q-95 '+(len+8)+' -78 '+(len+10+20*fold)+'C-61 '+(len+5+45*fold)+' -11 '+(len+53+30*fold)+' 13 '+(len+27+49*fold)+
      'Q73 '+(len+32+44*fold)+' 91 '+(len+10);
    const outer='Q94 '+(len-9)+' 90 '+(len-51)+'C94 '+(len-r*.34)+' 88 '+(103+r*.35)+' 88 95Q87 78 70 64';
    const shell=new Path2D(inner+middle+outer+'Z');
    draw(g,shell,shade(g,-94,96,96,101,'#8c7155','#ad8f70','#b89a75','#b3936e','#9d8064'));
    draw(g,inner+'M91 '+(len+10)+outer,null,2.7);
    if(fold>.001){
      g.save();g.globalAlpha*=fold;
      draw(g,'M-90 '+(len-24)+middle,null,2.8);
      g.restore();
    }
    inside(g,shell,()=>{
      g.save();g.translate(0,72);g.scale(1,r/505);
      // Change the key side smoothly as the wrist passes the elbow.
      for(const direction of [1,-1]){
        const k=(1+direction*near)*.5;
        if(k<.001)continue;
        g.save();g.scale(direction,1);g.globalAlpha*=k;
        draw(g,'M-112 -14L-41 -14Q-32 135 -16 204L-58 163L-25 252Q-63 195 -68 172Q-48 291 -56 454L-64 573L-110 623Z','#705840');
        draw(g,'M-47 0L-37 29L-75 136L-52 20L-70 37Z','#5c4434');
        draw(g,'M-70 240Q-52 341 -26 407L-63 343Z','#9b7a58');
        draw(g,'M88 14Q56 98 50 233L61 215L77 174L75 287L114 364Z','#c5a782');
        draw(g,'M55 364L93 465L79 434L48 353Z','#d6b38a65');
        g.restore();
      }
      g.restore();
      g.save();g.translate(0,len);g.globalAlpha*=fold;
      draw(g,'M-101 -46L-56 -110L-81 -36L-21 9L12 6L-58 -74L60 32L109 -31V94H-121Z','#735b44');
      draw(g,'M-79 5L-56 34L-5 48L68 35L26 68L-20 74L-73 46Z','#544234');
      draw(g,'M-71 -136Q-47 -97 15 -52L-25 -69Z','#8c6b50');
      g.restore();
    });
    draw(g,'M-68 8C-66 -27 6 -30 52 -12Q72 -6 68 14Q12 51 -68 8Z','#645247',2.3);
  }
  function cuff(g) {
    const rib='M-69 5Q-16 34 7 25Q36 22 68 4L77 75Q12 108 -78 76Z';
    draw(g,rib,shade(g,-67,33,72,39,'#b3ada8','#f0ebe4','#f8f6f0','#ded9d5','#a99f99'),3);
    draw(g,'M-72 31Q-9 63 71 30L74 51Q10 86 -75 52Z',
      shade(g,-62,45,75,38,'#1e1b1d','#343033','#1e1b1b'),1.8);
    draw(g,'M-59 15L-62 79M50 17L55 82',null,1.65,'#5d4e4577');
    draw(g,'M-78 73Q-3 102 76 73',null,2,'#6a5749');
  }

  // The still, folded-arm view shares the front rig's head, left lock,
  // expression controls and shoulders. Only the visible fingers are cut
  // from folded-arms.png. Both fabric overlaps are drawn separately here.
  function foldedArms(folded,upper) {
    return bake(40,810,958,720,g=>{
      upper(g,196,1347,1);
      opposite(g,c=>upper(c,208,1368,1));
      const back='M829 1272Q811 1238 756 1240L283 1279L201 1251L179 1374Q364 1480 750 1458Q809 1455 843 1402L875 1324Z';
      draw(g,back,
        shade(g,492,1252,511,1466,'#71543d','#ae8d67','#987453'),3.2);
      inside(g,back,()=>{
        draw(g,'M303 1312L565 1340L487 1310L756 1294L685 1328L570 1386L663 1376Q554 1422 404 1453L241 1403Z','#66503c');
        draw(g,'M590 1406L732 1344L689 1379L796 1330L755 1437L699 1452L646 1428L551 1448Z','#b99a72');
        draw(g,'M697 1272Q751 1253 813 1276L760 1276L682 1310Z','#55412d');
      });
      draw(g,'M562 1252L644 1048L689 1063L757 1129L735 1230L586 1329Z','#341e224d');
      const fingers='M592 1074L642 967Q644 951 663 941L701 905L750 902L796 916Q806 920 791 929Q783 933 749 926L715 929L686 951L717 939L774 950L814 974Q821 980 810 986Q803 990 771 975L725 968L679 989L720 978L768 983L804 996Q813 1001 802 1007Q794 1012 778 1005L723 998L675 1018L715 1013L777 1024Q795 1027 781 1035Q776 1042 728 1035L714 1036L678 1048L648 1105L598 1138Z';
      g.save();g.translate(22,57);
      draw(g,fingers,'#d8b5a3',3.1,'#623b32');
      inside(g,fingers,()=>g.drawImage(folded,580,890,256,258,580,890,256,258));
      g.restore();
      draw(g,'M500 1182L612 1120Q616 1166 633 1202L564 1262Z',
        shade(g,536,1144,603,1224,'#f9f6f1','#cbc3c1'),3);
      draw(g,'M566 1144Q572 1193 596 1233L611 1220Q595 1182 589 1133Z',trim,2);
      const front='M127 1290Q166 1255 244 1245L517 1179Q552 1163 570 1156Q573 1210 601 1264L544 1315Q453 1370 252 1439Q194 1458 144 1411L113 1378Z';
      draw(g,front,shade(g,295,1225,352,1412,'#c1a27d','#b79872','#a58763','#816347'),3.2);
      inside(g,front,()=>{
        draw(g,'M87 1408Q138 1406 223 1350L298 1344L366 1312L294 1373Q470 1285 559 1177L515 1284L435 1323L531 1290L561 1353L203 1496L85 1432Z','#68513b');
        draw(g,'M193 1427Q318 1394 426 1321L392 1355L476 1334L270 1440Z','#b6956e');
        draw(g,'M132 1362L159 1284L242 1253L175 1303L219 1287Z','#94724e');
        draw(g,'M308 1250L546 1169L428 1222Z','#d7b99288');
        draw(g,'M558 1153Q561 1215 591 1273',null,3,'#866448');
      });
    });
  }

  window.makeWardrobe=function makeWardrobe(art) {
    if(!art?.jacket)return null;
    // Lab-only sessions never allocate the additional wardrobe canvases.
    let sleeve,shirtLayer,tieLayer,bottom,arms;
    function upper(g,x,y,flex) {
      sleeve??=makeUpper();sleeve(g,x,y,flex);
    }
    function lower(g) {
      bottom??=bake(90,1260,858,3064,c=>lowerBody(c,[stocking(art.jacket,false),stocking(art.jacket,true)]));
      bottom(g);
    }
    function torso(g,p) {
      shirtLayer??=bake(55,464,924,1892,c=>{
        backHair(c,art.front);
        panel(c);opposite(c,panel);shirt(c);collar(c);
      });
      tieLayer??=bake(459,882,132,751,tie);
      shirtLayer(g);
      g.save();g.translate(516,900);
      g.rotate(Math.max(-.043,Math.min(.043,(p.hair||0)*.37-(p.sway||0)*.45)));
      g.translate(-516,-900);tieLayer(g);g.restore();
    }
    function folded(g) {
      arms??=foldedArms(art.folded,upper);
      arms(g);
    }
    return {torso,lower,upper,forearm,cuff,folded};
  };
})();
