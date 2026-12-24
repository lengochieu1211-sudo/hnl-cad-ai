import type { Camera2D } from './renderer';
export interface ModelView { centerX:number;centerY:number;viewHeight:number;aspectRatio:number }
type Vec={x?:number;y?:number;z?:number};
type Candidate={name?:string;center?:Vec;viewTarget?:Vec;viewDirectionFromTarget?:Vec;viewHeight?:number;aspectRatio?:number;viewTwistAngle?:number;viewMode?:number;lowerLeftCorner?:Vec;upperRightCorner?:Vec};
/** A saved VPORT table view is valid for this 2D camera only when it is a
 * single, untwisted plan view facing +Z with no perspective/clipping. */
export function sourceModelView(entries:readonly Candidate[]):ModelView|undefined {
 const active=entries.filter(v=>v.name?.trim().toUpperCase()==='*ACTIVE');
 if(active.length!==1)return undefined;
 const v=active[0],c=v.center,d=v.viewDirectionFromTarget,t=v.viewTarget;
 const h=v.viewHeight,a=v.aspectRatio;
 if(!c||!d||!Number.isFinite(c.x)||!Number.isFinite(c.y)||!Number.isFinite(d.x)||!Number.isFinite(d.y)||!Number.isFinite(d.z)||!(d.z!>0)||Math.abs(d.x!)>1e-8*Math.abs(d.z!)||Math.abs(d.y!)>1e-8*Math.abs(d.z!))return undefined;
 if(!(typeof h==='number'&&Number.isFinite(h)&&h>0&&typeof a==='number'&&Number.isFinite(a)&&a>0&&Number.isFinite(h*a)))return undefined;
 if(v.viewTwistAngle!==undefined&&(!Number.isFinite(v.viewTwistAngle)||Math.abs(v.viewTwistAngle)>1e-8))return undefined;
 if(v.viewMode!==undefined&&(!Number.isFinite(v.viewMode)||(v.viewMode&7)!==0))return undefined;
 if(v.lowerLeftCorner&&v.upperRightCorner && !(Math.abs((v.lowerLeftCorner.x??NaN)-0)<1e-6&&Math.abs((v.lowerLeftCorner.y??NaN)-0)<1e-6&&Math.abs((v.upperRightCorner.x??NaN)-1)<1e-6&&Math.abs((v.upperRightCorner.y??NaN)-1)<1e-6))return undefined;
 if(t&&(!Number.isFinite(t.x)||!Number.isFinite(t.y)))return undefined;
 const centerX=c.x!+(t?.x??0),centerY=c.y!+(t?.y??0);
 return Number.isFinite(centerX)&&Number.isFinite(centerY)?{centerX,centerY,viewHeight:h,aspectRatio:a}:undefined;
}
export function cameraForSourceView(view:ModelView|undefined,width:number,height:number):Camera2D|undefined {
 if(!view||width<=0||height<=0)return undefined;
 const zoom=Math.min(width/(view.viewHeight*view.aspectRatio),height/view.viewHeight);
 if(!Number.isFinite(zoom)||zoom<1e-10||zoom>1e8)return undefined;
 const offsetX=width/2-view.centerX*zoom,offsetY=height/2+view.centerY*zoom;
 return Number.isFinite(offsetX)&&Number.isFinite(offsetY)?{zoom,offsetX,offsetY}:undefined;
}
