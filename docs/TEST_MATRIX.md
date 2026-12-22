# Test Matrix

## Python parser
P01 source example; P02 alternate wording; P03 decimal dimensions; P04 unit conversion; P05 missing W; P06 missing required field; P07 ambiguous L1/L2; P08 conflicting values; P09 negative/zero; P10 irrelevant numbers; P11 conflicting hole counts; P12 strict JSON schema.

## C# validation
C01 compact fixture valid; C02 heavy-duty valid; C03 invalid fixture rejected; C04 T=2 passes; C05 T<2 fails; C06 D=0.5W passes; C07 D>0.5W fails; C08 edge equality passes; C09 below edge clearance fails; C10 bend equality passes; C11 below bend clearance fails; C12 hole fit; C13 excessive N; C14 NaN/infinity rejected; C15 missing field rejected; C16 multiple violations returned.

## Geometry
G01 STL non-empty; G02 OBJ loadable if supported; G03 dimensions within tolerance; G04 2N through-holes; G05 bend present; G06 mesh loadability; G07 watertight check only if claimed; G08 positive reproducible mass; G09 invalid input creates no output.

## DXF
D01 exact four layers; D02 front view; D03 top view; D04 L1/L2/T/R labels; D05 W/D/hole spacing; D06 centre marks on CENTERLINES; D07 dimensions on DIMENSIONS; D08 outlines on VISIBLE_EDGES; D09 title block on TITLE_BLOCK; D10 parameters; D11 mass; D12 reopen with compatible reader.

## Integration
Natural language -> JSON -> validate -> STL -> DXF; JSON -> same pipeline; invalid design -> no CAD artifact; missing backend -> actionable error.
