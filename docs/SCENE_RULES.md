# Scene rules

Placement rules for the street scene below the slab, with the measured values the builders use. Each rule names the
EditMode test in `Assets/Tests/EditMode/SiteSceneTests.cs` that checks it. A rule with no test is marked "no test".
Add a rule here, with its test, whenever a visual logic error turns up (two buildings reading as one, a person
inside a car), so the same mistake cannot come back unnoticed.

Coordinates: metres, x across (0 is under the plank), z along the side streets (+z is ahead, towards the industrial
zone), y up (the slab top is 0; the street is at -9).

## Streets and sidewalks

| Rule | Values | Test |
| --- | --- | --- |
| The street lies one slab height below the trainee. | street y = -9, sidewalk top -8.85 | `Street_IsSlabHeightBelow` |
| Side streets run on to the main road; sidewalks stop at the junctions. | side streets centred at x = ±10 | `SideStreets_RunOnToTheMainRoad_AndSidewalksLeaveTheJunctionsOpen` |
| Sidewalks are 2.5 m wide on both sides of a side street. | inner x 4 to 6.5, outer 13.5 to 16 (shop faces at 16) | `SidewalkWalkers_WalkTheSideStreetSidewalks` |
| Curbs line the street under the plank. | | `Curbs_LineTheStreetUnderThePlank` |
| The main road has lane markings and zebra crossings. | | `MainRoad_HasLaneMarkings_AndZebraCrossings` |
| Traffic drives on the right. | | no test (checked by hand 2026-12-07); `Traffic_RunsBelow_...` checks only where traffic runs |
| No roads or traffic in the industrial zone. | | `IndustrialZone_HasNoRoadsOrTraffic` |

## Vehicles

| Rule | Values | Test |
| --- | --- | --- |
| Parked cars stand on the road at the curb, never on the sidewalk, on both sides of the one-way side streets. | centres 2.55 m from the street centre; mirrors 0.95 m beyond, leaving 0.6 m to the cars driving down the middle | no test (position) |
| Parked cars face the way the one-way traffic of their street drives. | westmost side street southbound, then alternating (`StreetTraffic.SideStreetIsSouthbound`) | `SideStreets_AreOneWay_AlternatingFromTheWest` (direction rule; the merged parked-car mesh itself is not checked) |
| Moving near vehicles (the plank-street cars and the scripted truck) turn their wheels by the distance driven; far traffic and parked cars keep one mesh. | one renderer per axle on the body's material; turn per frame at most 0.35 of the 5-spoke period (strobe) | `WheelSpinTests`, `WheelSpinTrafficTests` |
| Parked cars stand only within 20 m of the plank (`SiteDetails.ParkedCarStreetLimit`); cars within 12.5 m of the trainee get the full mesh (`SiteDetails.ParkedCarFullDetailRadius`), farther ones the low LOD. Audit 2026-12-09: the 55 farther cars were never seen from the plank. | | `RenderCost_StaysInsideAPrototypeBudget` (triangles) |

## Traffic

| Rule | Values | Test |
| --- | --- | --- |
| Every car comes in and leaves at a far end of the main road (320 m, behind the 300 m backdrop); none appears or vanishes in view. | | `TrafficRoutes_StartAndEndAtTheFarMainRoadEnds_AndStayOnTheAsphalt` |
| Neighbourhood cars follow fixed routes on the asphalt; every turn off and onto the main road is a right turn, no car crosses the median. | side streets one way, alternating; plank street one way west to east | `TrafficRoutes_StartAndEndAtTheFarMainRoadEnds_AndStayOnTheAsphalt` |
| Cars on the same lane or route keep 9 m to the one ahead; none drives through another. | | no test (runtime) |
| Light traffic. | | no test |

## Surfaces

| Rule | Values | Test |
| --- | --- | --- |
| Road and sidewalk surfaces never overlap at the same height (coplanar overlaps flicker). | tops at least 3 cm apart where they overlap | `RoadAndSidewalkSurfaces_DoNotOverlapAtTheSameHeight` |

## People

| Rule | Values | Test |
| --- | --- | --- |
| Sidewalk walkers keep to the curb half of the sidewalks, clear of the people at the shop faces. | inner lane x = ±(RowHalf + 1.6) = ±5.6, outer lane x = ±(16 - 1.25) = ±14.75 | `SidewalkWalkers_DoNotWalkThroughParkedCarsOrStandingPeople` |
| A walker's body (0.3 m half width, 2 m tall) touches no parked car and no standing person. | | `SidewalkWalkers_DoNotWalkThroughParkedCarsOrStandingPeople` |
| Standing people stand at the shop faces, clear of the walkers. | 0.3 to 0.45 m out from the face | `SidewalkWalkers_DoNotWalkThroughParkedCarsOrStandingPeople` |
| Props stay clear of the trainee's walk to the plank. | | `SiteProps_StayClearOfTheWalkToThePlank` |

## Buildings

| Rule | Values | Test |
| --- | --- | --- |
| Flats are 2 to 5 storeys, mostly 3. | 3 m storeys | `Flats_Are2To5Storeys_Mostly3` |
| Attached neighbours never share the facade colour or the storey count, so two buildings never read as one. | height difference > 2 m | `AttachedFlats_ReadAsSeparateBuildings` |
| A facade wall holds a whole number of 3 m window bays (the texture is stretched to fit), so no cut window sits at a block's end and no window runs across two buildings. | stretch at most ±17 % | `FlatFacades_EndOnWholeWindowBays` |
| Balconies sit on the same bays as the facade windows. | bay = wall length / round(length / 3) | no test |
| Flats have hipped clay-tile roofs, balconies and ground-floor shops. | 0.5 m roof overhang | `Flats_HaveHippedRoofs_Balconies_AndShops` |
| Shop signs and their boards stay under the first-floor balconies. | glass 0.15-2.15 m, shutter box 2.25-2.43 m, sign board 2.45-2.88 m, balcony slab bottom 2.90 m above the street | `ShopSigns_StayUnderTheFirstFloorBalconies_AndVary` |
| Shop signs vary: real typefaces, colours and layouts (rendered by `Tools/signs.py`, OFL fonts in `Tools/Fonts`). | 30 faces, 12:1 | `ShopSigns_StayUnderTheFirstFloorBalconies_AndVary` |
| Cross streets break the rows with a 13 m gap. | | no test |

## Trees

| Rule | Values | Test |
| --- | --- | --- |
| Tree crowns are vertical billboard cards; they are invisible from straight above. Fine from the slab, wrong for a top view. | | no test |
