// @description Rehace un plano dañado (correr en 3 pasos guardando entre cada uno: modelo=true; luego traerLayouts=true; luego geomap=true, que la manda al fondo) dentro del dibujo activo (creado desde SINCO SAC.dwt): trae la geolocalización, todo el espacio modelo y los layouts indicados del DWG de origen (bloques, capas y estilos de la plantilla tienen prioridad), copia la configuración de impresión y borra los layouts de la plantilla que no se usan. No trae objetos de Civil 3D ni sus estilos (eso es lo que suele estar dañado).
// @write true
// @param origen string | Ruta del DWG de origen (respaldo del plano dañado).
// @param layouts string[] | Layouts a traer del origen (p. ej. C01).
// @param borrarLayoutsPlantilla bool true | Borrar los layouts de la plantilla que no estén en la lista.
// @param modelo bool true | Traer el espacio modelo (sin GEOMAPIMAGE).
// @param geomap bool false | Traer solo la(s) GEOMAPIMAGE (guardar antes: es la parte inestable).
// @param traerLayouts bool true | Traer los layouts.
var R_=new Dictionary<string,object>(); var avisos=new List<string>();
using(var src=new Database(false,true)){
 src.ReadDwgFile(origen,FileOpenMode.OpenForReadAndAllShare,true,""); src.CloseInput(true);
 // 1) geolocalización
 try{ ObjectId gs=src.GeoDataObject; if(!gs.IsNull){ bool tiene=false; try{ tiene=!Database.GeoDataObject.IsNull; }catch{}
   if(!tiene){ using(var t2=src.TransactionManager.StartOpenCloseTransaction()){ var g=(GeoLocationData)t2.GetObject(gs,OpenMode.ForRead);
     var n=new GeoLocationData(); n.BlockTableRecordId=SymbolUtilityServices.GetBlockModelSpaceId(Database); n.PostToDb();
     n.CoordinateSystem=g.CoordinateSystem; n.TypeOfCoordinates=g.TypeOfCoordinates; n.HorizontalUnits=g.HorizontalUnits; n.VerticalUnits=g.VerticalUnits;
     n.DesignPoint=g.DesignPoint; n.ReferencePoint=g.ReferencePoint; n.NorthDirectionVector=g.NorthDirectionVector; n.ScaleEstimationMethod=g.ScaleEstimationMethod; n.ScaleFactor=g.ScaleFactor;
     try{ n.UpDirection=g.UpDirection; }catch{} R_["geo"]="creada"; } } else R_["geo"]="ya tenía"; } }catch(System.Exception ex){ avisos.Add("geo: "+ex.Message); }
 // 2) espacio modelo (sin objetos AECC)
 if(modelo||geomap){ var ids=new ObjectIdCollection(); int civ=0,gm=0;
 using(var t2=src.TransactionManager.StartOpenCloseTransaction()){ var sms=(BlockTableRecord)t2.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(src),OpenMode.ForRead);
  foreach(ObjectId id in sms){ var dx=id.ObjectClass.DxfName; if(dx.StartsWith("AECC")){civ++;continue;} bool esGm=dx=="GEOMAPIMAGE"; if(esGm) gm++; if(esGm?geomap:modelo) ids.Add(id);} }
 if(ids.Count>0){ var map=new IdMapping(); src.WblockCloneObjects(ids,SymbolUtilityServices.GetBlockModelSpaceId(Database),map,DuplicateRecordCloning.Ignore,false); }
 if(modelo||geomap){ var msD=(BlockTableRecord)Transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(Database),OpenMode.ForRead); var gid=new ObjectIdCollection(); foreach(ObjectId id in msD){ var dx2=id.ObjectClass.DxfName; if(dx2=="GEOMAPIMAGE"||dx2=="IMAGE") gid.Add(id);} if(gid.Count>0){ var dot=(DrawOrderTable)Transaction.GetObject(msD.DrawOrderTableId,OpenMode.ForWrite); dot.MoveToBottom(gid); R_["imagenesAlFondo"]=gid.Count; } }
 R_["modelo"]=ids.Count; if(gm>0&&!geomap) avisos.Add(gm+" GEOMAPIMAGE sin traer (geomap=true aparte, guardando antes)"); if(civ>0) avisos.Add(civ+" objetos de Civil 3D no copiados"); }
 // 3) layouts
 var lm=(DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId,OpenMode.ForRead); var bt=(BlockTable)Transaction.GetObject(Database.BlockTableId,OpenMode.ForRead);
 var lmS=new List<object>();
 foreach(var ln in (traerLayouts?layouts:new string[0])){
  ObjectId slid; using(var t2=src.TransactionManager.StartOpenCloseTransaction()){ var sd=(DBDictionary)t2.GetObject(src.LayoutDictionaryId,OpenMode.ForRead); slid=sd.GetAt(ln); }
  // layout destino
  ObjectId dlid; var mgr=LayoutManager.Current;
  if(lm.Contains(ln)) dlid=lm.GetAt(ln); else dlid=mgr.CreateLayout(ln);
  var dl=(Layout)Transaction.GetObject(dlid,OpenMode.ForWrite);
  var pids=new ObjectIdCollection();
  using(var t2=src.TransactionManager.StartOpenCloseTransaction()){ var sl=(Layout)t2.GetObject(slid,OpenMode.ForRead);
   try{ dl.CopyFrom(sl); }catch(System.Exception ex){ avisos.Add(ln+" impresión: "+ex.Message); }
   var sb=(BlockTableRecord)t2.GetObject(sl.BlockTableRecordId,OpenMode.ForRead);
   foreach(ObjectId id in sb){ if(id.ObjectClass.DxfName.StartsWith("AECC")) continue; if(id.ObjectClass.DxfName=="VIEWPORT"){ var v=(Viewport)t2.GetObject(id,OpenMode.ForRead); if(v.Number==1) continue; } pids.Add(id);} }
  // borra lo que tenga el layout destino (viewport por defecto de la plantilla)
  var db_=(BlockTableRecord)Transaction.GetObject(dl.BlockTableRecordId,OpenMode.ForRead); int borr=0;
  foreach(ObjectId id in db_){ var e=(Entity)Transaction.GetObject(id,OpenMode.ForRead); if(e is Viewport v0 && v0.Number==1) continue; if(e is Viewport) { e.UpgradeOpen(); e.Erase(); borr++; continue;} e.UpgradeOpen(); e.Erase(); borr++; }
  var pm=new IdMapping(); src.WblockCloneObjects(pids,dl.BlockTableRecordId,pm,DuplicateRecordCloning.Ignore,false);
  int nv=0; foreach(IdPair p in pm){ if(p.IsCloned&&p.IsPrimary&&p.Value.ObjectClass.DxfName=="VIEWPORT"){ var v=(Viewport)Transaction.GetObject(p.Value,OpenMode.ForWrite); v.On=true; nv++; } }
  lmS.Add(new{layout=ln,objetos=pids.Count,viewports=nv,borradosPlantilla=borr});
 }
 R_["layouts"]=lmS;
}
// 4) layouts de la plantilla que sobran
if(borrarLayoutsPlantilla&&traerLayouts){ var quitar=new List<string>(); var lm2=(DBDictionary)Transaction.GetObject(Database.LayoutDictionaryId,OpenMode.ForRead);
 foreach(DBDictionaryEntry e in lm2){ if(e.Key=="Model"||layouts.Contains(e.Key)) continue; quitar.Add(e.Key);}
 if(layouts.Length>0){ try{ LayoutManager.Current.CurrentLayout=layouts[0]; }catch{} }
 foreach(var q in quitar){ try{ LayoutManager.Current.DeleteLayout(q);}catch(System.Exception ex){avisos.Add("borrar "+q+": "+ex.Message);} }
 R_["layoutsBorrados"]=quitar; }
if(avisos.Count>0) R_["avisos"]=avisos;
return R_;
