// @description Formato SINCO en láminas existentes (2/3): cotas al estilo SINCO en capa A - COTAS (conserva factor lineal, decimales y texto), leaders a "SINCO - Texto" 2.5, textos a CENTURY GOTHIC, viewports a SC_CIV_00_VENTANA y títulos de bloque antiguo a TITULO SINCO. Requiere haber corrido sinco_membrete.
// @write true
// @param layouts string[] | Layouts a procesar.
// @param titleBlocks string[] 07-TI | Bloques de título antiguos a reemplazar por TITULO SINCO.
// @param titleTag string ELEVACION | Atributo del título (coincidencia parcial).
// @param scaleTag string ESCALA | Atributo de la escala.
// @param textMin number 2.0 | Altura mínima de textos sueltos (mm de papel).
// @param leaderHeight number 2.5 | Altura de texto de leaders.
var C=new Dictionary<string,int>(); void Cn(string k){C[k]=C.TryGetValue(k,out var v)?v+1:1;}
var lm=(DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId,OpenMode.ForRead);
var tsCG=((TextStyleTable)Transaction.GetObject(Database.TextStyleTableId,OpenMode.ForRead))["CENTURY GOTHIC"]; var dsS=((DimStyleTable)Transaction.GetObject(Database.DimStyleTableId,OpenMode.ForRead))["SINCO"]; var dsRec=(DimStyleTableRecord)Transaction.GetObject(dsS,OpenMode.ForRead); var mlS=((DBDictionary)Transaction.GetObject(Database.MLeaderStyleDictionaryId,OpenMode.ForRead)).GetAt("SINCO - Texto");
var titDef=(BlockTableRecord)Transaction.GetObject(((BlockTable)Transaction.GetObject(Database.BlockTableId,OpenMode.ForRead))["TITULO SINCO"],OpenMode.ForRead);
var titAtts=titDef.Cast<ObjectId>().Select(i=>Transaction.GetObject(i,OpenMode.ForRead)).OfType<AttributeDefinition>().Where(a=>!a.Constant).ToList();
string Esc(string s){ s=(s??"").Trim(); var m=System.Text.RegularExpressions.Regex.Match(s,@"1\s*:\s*([\d.,]+)"); return m.Success?"Escala 1:"+m.Groups[1].Value:s; }
string Tit(string s){ s=(s??"").Trim(); if(s.StartsWith("%%u")) s="%%U"+s.Substring(3); return s; }
foreach(var ln in layouts){ var btr=(BlockTableRecord)Transaction.GetObject(((Layout)Transaction.GetObject(lm.GetAt(ln),OpenMode.ForRead)).BlockTableRecordId,OpenMode.ForWrite);
 foreach(var id in btr.Cast<ObjectId>().ToList()){ var en=(Autodesk.AutoCAD.DatabaseServices.Entity)Transaction.GetObject(id,OpenMode.ForWrite); if(en.IsErased) continue;
  switch(en){
   case Dimension dm: { double lf=dm.Dimlfac; int dec=dm.Dimdec; double rnd=dm.Dimrnd; int zin=dm.Dimzin; string post=dm.Dimpost; var txt=dm.DimensionText; dm.DimensionStyle=dsS; dm.SetDimstyleData(dsRec); dm.Dimlfac=lf; dm.Dimdec=dec; dm.Dimrnd=rnd; dm.Dimzin=zin; dm.Dimpost=post; dm.DimensionText=txt; dm.Layer="A - COTAS"; dm.ColorIndex=256; dm.RecomputeDimensionBlock(true); Cn("cotas"); break; }
   case MLeader ml: { if(ml.ContentType!=ContentType.MTextContent){Cn("leaders con bloque (sin cambio)");break;} var mt=ml.MText; ml.MLeaderStyle=mlS; ml.Annotative=AnnotativeStates.False; ml.Scale=1; ml.ArrowSize=2; ml.LandingGap=2; ml.DoglegLength=2; ml.TextStyleId=tsCG; ml.TextHeight=leaderHeight; mt.TextStyleId=tsCG; mt.TextHeight=leaderHeight; ml.MText=mt; ml.Layer="SC_TEXT"; ml.ColorIndex=256; Cn("leaders"); break; }
   case MText m: { if(m.Layer=="SC_CIV_00_NOTA_TXT"){ m.TextStyleId=tsCG; break; } m.TextStyleId=tsCG; m.TextHeight=Math.Max(textMin,m.TextHeight); m.Layer="SC_TEXT"; m.ColorIndex=256; Cn("mtext"); break; }
   case DBText t: { var h=t.Height; t.TextStyleId=tsCG; t.Height=h<textMin?textMin:h; t.WidthFactor=1; t.Layer="SC_TEXT"; t.ColorIndex=256; if(t.HorizontalMode!=TextHorizontalMode.TextLeft||t.VerticalMode!=TextVerticalMode.TextBase) t.AdjustAlignment(Database); Cn("textos"); break; }
   case Viewport vp when vp.Number!=1 && vp.CustomScale>1.5: { vp.Layer="SC_CIV_00_VENTANA"; Cn("viewports"); break; }
   case BlockReference br when titleBlocks.Contains(br.Name): { string a1="",a2=""; double cx=br.Position.X, top=br.Position.Y; Extents3d? ex=null;
       foreach(ObjectId a in br.AttributeCollection){ var ar=(AttributeReference)Transaction.GetObject(a,OpenMode.ForRead); if(ar.Tag.Contains(titleTag)){ a1=ar.TextString; try{ ex=ar.GeometricExtents; }catch{} } else if(ar.Tag.Contains(scaleTag)) a2=ar.TextString; }
       if(ex.HasValue){ cx=(ex.Value.MinPoint.X+ex.Value.MaxPoint.X)/2; top=ex.Value.MaxPoint.Y; }
       var nb=new BlockReference(new Point3d(cx,top+2.5,0),titDef.ObjectId){Layer="SC_TITULO"}; btr.AppendEntity(nb); Transaction.AddNewlyCreatedDBObject(nb,true);
       foreach(var ad in titAtts){ var ar=new AttributeReference(); ar.SetAttributeFromBlock(ad,nb.BlockTransform); ar.TextString= ad.Tag=="TITULO"?Tit(a1):Esc(a2); nb.AttributeCollection.AppendAttribute(ar); Transaction.AddNewlyCreatedDBObject(ar,true); ar.AdjustAlignment(Database); }
       br.Erase(); Cn("títulos"); break; }
  } } }
return C;
