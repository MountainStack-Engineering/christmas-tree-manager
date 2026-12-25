"""Build the local map from Geofabrik oberbayern-latest.osm.pbf with osmium and shapely.
Run from the repository root with the PBF path as the first argument.
Output contains adapted OpenStreetMap data © OpenStreetMap contributors, ODbL 1.0.
"""
from collections import defaultdict
import gzip
import json
from pathlib import Path
import sys
import osmium
from shapely.geometry import LineString, Point, Polygon

def features(source):
    box = osmium.osm.Box(12.54, 47.79, 12.80, 47.96)
    reader = osmium.FileProcessor(source).with_locations("sparse_mem_array")
    for item in reader.with_filter(osmium.filter.EntityFilter(osmium.osm.NODE | osmium.osm.WAY)):
        if item.is_node():
            if box.contains(item.location) and ("addr:housenumber" in item.tags or "place" in item.tags):
                yield dict(item.tags), [(item.location.lon, item.location.lat)]
        elif len(item.nodes) and box.contains(item.nodes[0].location):
            yield dict(item.tags), [(p.lon, p.lat) for p in item.nodes]


def build(rows, folder):
    folder.mkdir(exist_ok=True, parents=True)
    buildings = defaultdict(list)
    nodes = defaultdict(list)
    addresses = []
    geometry = []
    for tags, points in rows:
        get = tags.get
        zip_code = get("addr:postcode")
        street = get("addr:street") or get("addr:place")
        if zip_code in ("83278", "83362") and street and get("addr:housenumber"):
            key = f"{zip_code}\t{street}\t{get('addr:housenumber')}"
            if len(points) > 3 and points[0] == points[-1]:
                buildings[key].append(Polygon(points))
            elif len(points) == 1:
                nodes[key].append(Point(points[0]))
        road = get("highway")
        name = get("name", "")
        if len(points) == 1:
            if not name or get("place") not in ("town", "village", "suburb", "hamlet", "neighbourhood"):
                continue
            layer = 10 if get("place") in ("town", "village") else 9
        elif road in ("motorway", "trunk", "primary", "secondary", "tertiary"):
            layer = 8
        elif road in ("residential", "living_street", "unclassified", "pedestrian") or (road and road.endswith("_link")):
            layer = 7
        elif road in ("service", "track", "cycleway", "footway", "path", "steps"):
            layer = 6
        elif get("railway") == "rail":
            layer = 5
        elif get("waterway") in ("river", "stream", "canal"):
            layer = 4
        elif points[0] != points[-1]:
            continue
        elif get("building"):
            layer = 3
        elif get("natural") == "water" or get("waterway") == "riverbank":
            layer = 2
        elif get("landuse") in ("forest", "meadow", "grass", "orchard", "cemetery") or get("natural") == "wood" or get("leisure") in ("pitch", "park"):
            layer = 1
        elif get("landuse") in ("residential", "industrial", "commercial", "retail"):
            layer = 0
        else:
            continue
        if len(points) > 1:
            points = LineString(points).simplify(.000009 if layer >= 3 else .00004, preserve_topology=False).coords
        xy = [n for x, y in points for n in (round((x-12.54)*100000), round((y-47.79)*100000))]
        geometry.append([layer, name if layer >= 7 else "", *xy])
    # An address node inside the building carrying that address is not a second house.
    for key in buildings.keys() | nodes.keys():
        polygons = buildings[key]
        locations = [building.representative_point() for building in polygons]
        locations.extend(node for node in nodes[key] if not any(poly.covers(node) for poly in polygons))
        for point in locations:
            addresses.append(f"{key}\t{point.y:.6f}\t{point.x:.6f}")
    payload = json.dumps(sorted(geometry), separators=(",", ":"), ensure_ascii=False).encode()
    (folder / "traunstein.json.gz").write_bytes(gzip.compress(payload, mtime=0))
    (folder / "addresses.txt").write_bytes(("\n".join(sorted(addresses)) + "\n").encode())


if __name__ == "__main__":
    build(features(sys.argv[1]), Path("src/ChristmasTreeManager/wwwroot/map"))
