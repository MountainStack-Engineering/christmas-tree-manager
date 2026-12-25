"""Build the directed street network used in CTM collection PDFs.

Run from the repository root with the same Geofabrik extract as build-collection-map.py.
Adapted OpenStreetMap data © OpenStreetMap contributors, ODbL 1.0.
"""
import gzip
import json
import math
from pathlib import Path
import sys
import osmium

STREETS = {"primary", "secondary", "tertiary", "unclassified", "residential", "living_street",
           "primary_link", "secondary_link", "tertiary_link", "service"}


def direction(tags):
    access = next((tags[k] for k in ("motorcar", "motor_vehicle", "vehicle", "access") if k in tags), "yes")
    if access not in {"yes", "permissive", "destination", "designated", "delivery"}:
        return None
    if tags.get("service") in {"driveway", "parking_aisle", "emergency_access", "drive-through"}:
        return None
    default = "yes" if tags.get("junction") == "roundabout" else "no"
    return {"yes": 1, "1": 1, "true": 1, "-1": -1, "no": 0, "0": 0, "false": 0}.get(tags.get("oneway", default))


def network(source):
    box = osmium.osm.Box(12.54, 47.79, 12.80, 47.96)
    reader = osmium.FileProcessor(source).with_locations("sparse_mem_array")
    nodes = []
    ids = {}
    ways = []

    def node(x, y):
        nodes.append([round((x-12.54)*100000), round((y-47.79)*100000)])
        return len(nodes)-1

    for way in reader.with_filter(osmium.filter.EntityFilter(osmium.osm.WAY)):
        if way.tags.get("highway") not in STREETS or len(way.nodes) < 2 or not box.contains(way.nodes[0].location):
            continue
        travel = direction(way.tags)
        if travel is None:
            continue
        path = []
        previous = None
        for p in way.nodes:
            if previous:
                x, y = previous
                # Short virtual edges keep the nearest routable point close to the house.
                count = math.ceil(math.hypot((p.lon-x)*75000, (p.lat-y)*111200)/16)
                for i in range(1, count):
                    path.append(node(x+(p.lon-x)*i/count, y+(p.lat-y)*i/count))
            if p.ref not in ids:
                ids[p.ref] = node(p.lon, p.lat)
            path.append(ids[p.ref])
            previous = p.lon, p.lat
        if travel == -1:
            path.reverse()
        ways.append([way.tags.get("name", ""), travel != 0, path])
    return {"nodes": nodes, "ways": ways}


if __name__ == "__main__":
    target = Path("src/ChristmasTreeManager/wwwroot/map/roads.json.gz")
    data = json.dumps(network(sys.argv[1]), separators=(",", ":"), ensure_ascii=False).encode()
    target.write_bytes(gzip.compress(data, mtime=0))
