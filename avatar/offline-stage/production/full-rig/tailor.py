"""Native simple-expression drivers for manual shoulder, elbow and ankle editing.
The same soft elbow cross sections as character/acting.js are recomputed from
the user's actual quaternion, not held at an old baked angle.
"""
import math
import numpy as np
def cloth_controls(arm,names,axes,driven):
    pose=arm.pose.bones
    def drive(target,prop,i,pairs,expression):
        if len(expression)>246:
            raise RuntimeError('Expression too long '+expression)
        fc=driven(target,prop,i,arm,pairs,expression)
        if not fc.driver.is_simple_expression:
            raise RuntimeError('Driver requires unsafe evaluation: '+expression)
    def helper(b,key,pairs,expression):
        # Deliberately stored on hidden non-deforming support bones so the
        # entire dependency chain lives in the armature; no Python handlers.
        b[key]=0.
        prop='["'+key+'"]'
        drive(b,prop,None,pairs,expression)
        return b.path_from_id()+prop
    def smooth(b,key,angle,lo,hi):
        x=helper(b,key+'Input',{'a':angle},f'min(1,max(0,(2*a-{lo})/({hi}-{lo})))')
        return helper(b,key,{'x':x},'x*x*(3-2*x)')
    def carrier(ctrl,b,prefix):
        # Convert the displayed anatomical axes back to source XYZ.
        pre=axes[names.index(b.name)]
        vars={k:b.path_from_id('rotation_quaternion')+f'[{i}]' for i,k in enumerate('wxyz')}
        divisor='*((1 if w>=0 else -1)/sqrt(max(1e-18,w*w+x*x+y*y+z*z)))'
        out={'w':helper(ctrl,prefix+'W',vars,'w'+divisor)}
        for row,k in zip(pre.T,'xyz'):
            lin=' + '.join('('+format(a,'.10g')+')*'+v for a,v in zip(row,'xyz') if abs(a)>.0000001)
            out[k]=helper(ctrl,prefix+k.upper(),vars,'('+lin+')'+divisor)
        out['a']=helper(ctrl,prefix+'Arc',out,'atan2(sqrt(x*x+y*y+z*z),w)')
        return out
    def part(b,q,k,extra=None):
        p={'a':q['a'],**(extra or {})}
        angle=f'a*({k})'
        drive(b,'rotation_quaternion',0,p,'cos('+angle+')')
        s=helper(b,'Slerp',p,'sin('+angle+')/max(1e-10,sin(a))')
        for i,x in enumerate('xyz',1):
            drive(b,'rotation_quaternion',i,{'v':q[x],'s':s},'v*s')
        return s
    for side in 'RL':
        ctrl=pose['SleeveFold_'+side]
        arm_q=carrier(ctrl,pose['Shoulder_'+side],'Shoulder')
        joint=carrier(ctrl,pose['Elbow_'+side],'Elbow')
        ankle=carrier(ctrl,pose['Ankle_'+side],'Ankle')
        part(ctrl,joint,'.5')
        part(pose['BootShaft_'+side],ankle,'-.78')
        cap=smooth(ctrl,'Cap',arm_q['a'],.071,1.31)
        part(pose['Drape_'+side+'_Cap'],arm_q,'.98*r',{'r':cap})
        raised=smooth(ctrl,'Lift',arm_q['a'],.24,1.53)
        upper=pose['Drape_'+side+'_Upper']
        for axis,step in ((0,.124),(2,.036)):
            drive(upper,'scale',axis,{'r':raised},f'1+{step}*r')
        # Residual of q*(0,1,0), with identity subtracted. A fold travels
        # along the inside/outside of the original bend, retaining volume.
        bend=helper(ctrl,'Bend',{'a':joint['a']},'sin(a)*sin(a)')
        for mm in (47,36,25,16,8,0,-8,-16,-25,-36,-47):
            b=pose['Drape_'+side+'_Fold'+str(mm)]
            d=mm*.001
            r=(d+.054)/.108
            r=r*r*(3-2*r)
            m=1-r;bias=4*m*r
            f=format(m,'.11g')
            s=part(b,joint,f)
            for axis,amount in ((0,.14),(2,.048)):
                drive(b,'scale',axis,{'t':bend},'1+'+format(amount*bias,'.11g')+'*t')
            inputs={**joint,'s':s,'t':bend}
            weight=f'({d*m:.12g}-{.004*bias:.12g}*t)'
            c=f'cos(a*{f})'
            for axis,(base,fold) in enumerate((
              ('x*y-w*z',f's*(s*x*y-{c}*z)'),
              ('-x*x-z*z','-s*s*(x*x+z*z)'),
              ('y*z+w*x',f's*(s*y*z+{c}*x)'))):
                formula=f'2*({weight}*({base})-({d})*({fold}))'
                drive(b,'location',axis,inputs,formula)
