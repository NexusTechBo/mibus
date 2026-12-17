import {
  detectFormat,
  GEO_FILE_ACCEPT,
  GeoFileError,
  MAX_GEO_CANDIDATES,
  MAX_GEO_FILE_BYTES,
  OUTSIDE_BOLIVIA_MESSAGE,
  parseGeoText,
  readGeoFile,
  SWAPPED_MESSAGE,
  TOO_MANY_CANDIDATES_MESSAGE,
  tooManyCandidatesMessage,
  WGS84_MESSAGE,
} from './geo-files';

const POLYGONS = { kinds: ['polygon'] as const };
const LINES = { kinds: ['line'] as const };

const SQUARE = [
  [-66.16, -17.4],
  [-66.15, -17.4],
  [-66.15, -17.39],
  [-66.16, -17.39],
  [-66.16, -17.4],
];

const HOLE = [
  [-66.158, -17.398],
  [-66.152, -17.398],
  [-66.152, -17.392],
  [-66.158, -17.398],
];

function kmlCoordinates(positions: number[][]): string {
  return positions.map(([lng, lat]) => `${lng},${lat},0`).join('\n          ');
}

function kmlPolygon(positions: number[][], holes: number[][][] = []): string {
  return `
      <Polygon>
        <outerBoundaryIs><LinearRing><coordinates>
          ${kmlCoordinates(positions)}
        </coordinates></LinearRing></outerBoundaryIs>
        ${holes
          .map(
            (hole) =>
              `<innerBoundaryIs><LinearRing><coordinates>${kmlCoordinates(hole)}</coordinates></LinearRing></innerBoundaryIs>`,
          )
          .join('')}
      </Polygon>`;
}

function kml(body: string): string {
  return `<?xml version="1.0" encoding="UTF-8"?>
<kml xmlns="http://www.opengis.net/kml/2.2"><Document>${body}</Document></kml>`;
}

function file(name: string, text: string, size = text.length) {
  return { name, size, text: () => Promise.resolve(text) };
}

describe('geo-files', () => {
  it('lee un Polygon de KML con su nombre y sin la altura', () => {
    const result = parseGeoText(
      kml(`<Placemark><name>Cercado</name>${kmlPolygon(SQUARE)}</Placemark>`),
      'zona.kml',
      POLYGONS,
    );
    expect(result.warnings).toEqual([]);
    expect(result.candidates).toEqual([{ kind: 'polygon', name: 'Cercado', coordinates: SQUARE }]);
  });

  it('cierra el anillo si el archivo no lo cierra', () => {
    const open = SQUARE.slice(0, -1);
    const result = parseGeoText(
      JSON.stringify({ type: 'Polygon', coordinates: [open] }),
      'zona.geojson',
      POLYGONS,
    );
    expect(result.candidates[0].coordinates).toEqual(SQUARE);
  });

  it('devuelve un candidato por polígono de un MultiGeometry para que el usuario elija', () => {
    const other = SQUARE.map(([lng, lat]) => [lng + 0.02, lat]);
    const result = parseGeoText(
      kml(
        `<Placemark><name>Quillacollo</name><MultiGeometry>${kmlPolygon(SQUARE)}${kmlPolygon(other)}</MultiGeometry></Placemark>
         <Placemark><name>Ruta</name><LineString><coordinates>-66.1,-17.3 -66.2,-17.4</coordinates></LineString></Placemark>`,
      ),
      'zonas.kml',
      POLYGONS,
    );
    expect(result.candidates.map((candidate) => candidate.name)).toEqual([
      'Quillacollo (1 de 2)',
      'Quillacollo (2 de 2)',
    ]);
    expect(result.candidates[1].coordinates).toEqual(other);
  });

  it('toma el anillo exterior e ignora los huecos con un aviso', () => {
    const fromKml = parseGeoText(
      kml(`<Placemark><name>Sacaba</name>${kmlPolygon(SQUARE, [HOLE])}</Placemark>`),
      'zona.kml',
      POLYGONS,
    );
    expect(fromKml.candidates[0].coordinates).toEqual(SQUARE);
    expect(fromKml.warnings).toEqual(['«Sacaba» tiene un hueco: se tomó solo el borde exterior.']);

    const fromGeoJson = parseGeoText(
      JSON.stringify({
        type: 'FeatureCollection',
        features: [
          {
            type: 'Feature',
            properties: { nombre: 'Tiquipaya' },
            geometry: { type: 'Polygon', coordinates: [SQUARE, HOLE, HOLE] },
          },
        ],
      }),
      'zonas.geojson',
      POLYGONS,
    );
    expect(fromGeoJson.candidates[0].coordinates).toEqual(SQUARE);
    expect(fromGeoJson.warnings).toEqual([
      '«Tiquipaya» tiene 2 huecos: se tomó solo el borde exterior.',
    ]);
  });

  it('lee los MultiPolygon de GeoJSON y nombra los polígonos sin nombre', () => {
    const result = parseGeoText(
      JSON.stringify({ type: 'MultiPolygon', coordinates: [[SQUARE], [SQUARE]] }),
      'zonas.json',
      POLYGONS,
    );
    expect(result.candidates.map((candidate) => candidate.name)).toEqual([
      'Polígono 1',
      'Polígono 2',
    ]);
  });

  it('omite los polígonos con coordenadas inválidas y avisa', () => {
    const result = parseGeoText(
      JSON.stringify({
        type: 'FeatureCollection',
        features: [
          {
            type: 'Feature',
            properties: { name: 'Mala' },
            geometry: {
              type: 'Polygon',
              coordinates: [
                [
                  [-66.1, 'x'],
                  [-66.2, -17.4],
                ],
              ],
            },
          },
          { type: 'Feature', properties: {}, geometry: { type: 'Polygon', coordinates: [SQUARE] } },
        ],
      }),
      'zonas.geojson',
      POLYGONS,
    );
    expect(result.candidates.map((candidate) => candidate.name)).toEqual(['Polígono 2']);
    expect(result.warnings).toEqual(['Se omitió «Mala»: sus coordenadas no son válidas.']);
  });

  it('rechaza un XML inválido', () => {
    expect(() => parseGeoText('<kml><Placemark></kml>', 'zona.kml', POLYGONS)).toThrow(
      new GeoFileError('El archivo no es un KML válido.'),
    );
  });

  it('rechaza un GeoJSON inválido, un archivo sin polígonos y un formato desconocido', () => {
    expect(() => parseGeoText('{ "type": ', 'zona.geojson', POLYGONS)).toThrow(
      'El archivo no es un GeoJSON válido.',
    );
    expect(() =>
      parseGeoText(
        JSON.stringify({ type: 'LineString', coordinates: SQUARE }),
        'ruta.geojson',
        POLYGONS,
      ),
    ).toThrow('El archivo no tiene polígonos.');
    expect(() => parseGeoText('lat,lng', 'zona.csv', POLYGONS)).toThrow(
      'Use un archivo KML o GeoJSON (.kml, .geojson o .json).',
    );
  });

  it('detecta el formato por la extensión o por el contenido', () => {
    expect(detectFormat('ZONA.KML', '')).toBe('kml');
    expect(detectFormat('zona.json', '')).toBe('geojson');
    expect(detectFormat('zona', '  <?xml')).toBe('kml');
    expect(detectFormat('zona', '{"type":"Polygon"}')).toBe('geojson');
    expect(detectFormat('zona.txt', 'hola')).toBeNull();
  });

  it('rechaza los archivos de más de 10 MB sin leerlos', async () => {
    const text = vi.fn(() => Promise.resolve(''));
    await expect(
      readGeoFile({ name: 'grande.kml', size: MAX_GEO_FILE_BYTES + 1, text }, POLYGONS),
    ).rejects.toThrow('El archivo pesa más de 10 MB');
    expect(text).not.toHaveBeenCalled();
  });

  it('lee un archivo de hasta 10 MB y rechaza los KMZ', async () => {
    const text = JSON.stringify({ type: 'Polygon', coordinates: [SQUARE] });
    const result = await readGeoFile(file('zona.geojson', text, MAX_GEO_FILE_BYTES), POLYGONS);
    expect(result.candidates).toHaveLength(1);
    await expect(readGeoFile(file('zona.kmz', ''), POLYGONS)).rejects.toThrow('KMZ');
  });

  it('adapta los mensajes de KMZ y del límite de 10 MB a recorridos o polígonos', async () => {
    const text = vi.fn(() => Promise.resolve(''));
    const big = { name: 'ruta.gpx', size: MAX_GEO_FILE_BYTES + 1, text };
    await expect(readGeoFile(big, LINES)).rejects.toThrow(
      'Exporte solo el recorrido que necesita o simplifíquelo con menos puntos.',
    );
    await expect(readGeoFile(big, POLYGONS)).rejects.toThrow('simplifique el límite');
    await expect(readGeoFile(file('ruta.kmz', ''), LINES)).rejects.toThrow(
      'o exporte el recorrido como GPX',
    );
    await expect(readGeoFile(file('zona.kmz', ''), POLYGONS)).rejects.not.toThrow('GPX');
    expect(text).not.toHaveBeenCalled();
  });

  it('acepta tuplas KML con espacios después de la coma', () => {
    const result = parseGeoText(
      kml(`<Placemark><name>Cercado</name><Polygon><outerBoundaryIs><LinearRing><coordinates>
        -66.16, -17.4 -66.15, -17.4, 0 -66.15 , -17.39 -66.16,-17.39
      </coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>`),
      'zona.kml',
      POLYGONS,
    );
    expect(result.warnings).toEqual([]);
    expect(result.candidates[0].coordinates).toEqual(SQUARE);
  });

  it('pide WGS84 si las coordenadas pasan de ±180/±90', () => {
    const projected = [
      [800000, 8075000],
      [801000, 8075000],
      [801000, 8076000],
      [800000, 8075000],
    ];
    expect(() =>
      parseGeoText(
        JSON.stringify({ type: 'Polygon', coordinates: [projected] }),
        'zona.geojson',
        POLYGONS,
      ),
    ).toThrow(new GeoFileError(WGS84_MESSAGE));

    const mixed = parseGeoText(
      JSON.stringify({ type: 'MultiPolygon', coordinates: [[projected], [SQUARE]] }),
      'zonas.geojson',
      POLYGONS,
    );
    expect(mixed.candidates).toHaveLength(1);
    expect(mixed.warnings).toEqual([
      'Se omitió «Polígono 1»: sus coordenadas no son longitud y latitud.',
      WGS84_MESSAGE,
    ]);
  });

  it('pide WGS84 si el GeoJSON declara otro crs y acepta el de WGS84', () => {
    const polygonWith = (crs: unknown) =>
      JSON.stringify({ type: 'Polygon', crs, coordinates: [SQUARE] });
    expect(() =>
      parseGeoText(
        polygonWith({ type: 'name', properties: { name: 'urn:ogc:def:crs:EPSG::32719' } }),
        'zona.geojson',
        POLYGONS,
      ),
    ).toThrow(
      `El GeoJSON declara el sistema de coordenadas urn:ogc:def:crs:EPSG::32719. ${WGS84_MESSAGE}`,
    );
    expect(() =>
      parseGeoText(polygonWith({ type: 'link', properties: {} }), 'zona.geojson', POLYGONS),
    ).toThrow(`El GeoJSON declara otro sistema de coordenadas. ${WGS84_MESSAGE}`);
    expect(
      parseGeoText(
        polygonWith({ type: 'name', properties: { name: 'urn:ogc:def:crs:OGC:1.3:CRS84' } }),
        'zona.geojson',
        POLYGONS,
      ).candidates,
    ).toHaveLength(1);
  });

  it('avisa si todo cae fuera de Bolivia y si latitud y longitud parecen invertidas', () => {
    const lima = SQUARE.map(([lng, lat]) => [lng - 10.9, lat + 5.4]);
    expect(
      parseGeoText(
        JSON.stringify({ type: 'Polygon', coordinates: [lima] }),
        'zona.geojson',
        POLYGONS,
      ).warnings,
    ).toEqual([OUTSIDE_BOLIVIA_MESSAGE]);

    const swapped = SQUARE.map(([lng, lat]) => [lat, lng]);
    const result = parseGeoText(
      JSON.stringify({ type: 'Polygon', coordinates: [swapped] }),
      'zona.geojson',
      POLYGONS,
    );
    expect(result.candidates).toHaveLength(1);
    expect(result.warnings).toEqual([SWAPPED_MESSAGE]);
  });

  it(`toma como máximo ${MAX_GEO_CANDIDATES} polígonos y avisa`, () => {
    const result = parseGeoText(
      JSON.stringify({
        type: 'MultiPolygon',
        coordinates: Array.from({ length: MAX_GEO_CANDIDATES + 5 }, () => [SQUARE]),
      }),
      'zonas.geojson',
      POLYGONS,
    );
    expect(result.candidates).toHaveLength(MAX_GEO_CANDIDATES);
    expect(result.candidates.at(-1)?.name).toBe(`Polígono ${MAX_GEO_CANDIDATES}`);
    expect(result.warnings).toEqual([TOO_MANY_CANDIDATES_MESSAGE]);
    expect(TOO_MANY_CANDIDATES_MESSAGE).toBe(
      'El archivo tiene más de 200 polígonos: se tomaron los primeros 200.',
    );
  });

  describe('recorridos', () => {
    const ROUTE = [
      [-66.16, -17.4],
      [-66.155, -17.398],
      [-66.15, -17.395],
    ];

    function gpx(body: string): string {
      return `<?xml version="1.0" encoding="UTF-8"?>
<gpx version="1.1" creator="prueba" xmlns="http://www.topografix.com/GPX/1/1">${body}</gpx>`;
    }

    function gpxPoints(tag: string, positions: number[][]): string {
      return positions
        .map(([lng, lat]) => `<${tag} lat="${lat}" lon="${lng}"><ele>2560</ele></${tag}>`)
        .join('');
    }

    function geoJson(value: unknown): string {
      return JSON.stringify(value);
    }

    it('acepta .gpx solo para recorridos', () => {
      expect(GEO_FILE_ACCEPT.polygon).toBe('.kml,.geojson,.json');
      expect(GEO_FILE_ACCEPT.line).toBe('.kml,.gpx,.geojson,.json');
    });

    it('detecta GPX por la extensión o por el contenido', () => {
      expect(detectFormat('RUTA.GPX', '')).toBe('gpx');
      expect(detectFormat('ruta', gpx(''))).toBe('gpx');
      expect(detectFormat('ruta', kml(''))).toBe('kml');
    });

    it('lee cada segmento de un trk de GPX y las rutas rte, sin la altura', () => {
      const second = ROUTE.map(([lng, lat]) => [lng + 0.01, lat]);
      const result = parseGeoText(
        gpx(`
          <trk><name>Ida 105</name>
            <trkseg>${gpxPoints('trkpt', ROUTE)}</trkseg>
            <trkseg>${gpxPoints('trkpt', second)}</trkseg>
          </trk>
          <trk><trkseg>${gpxPoints('trkpt', second)}</trkseg></trk>
          <rte><name>Planificada</name>${gpxPoints('rtept', ROUTE)}</rte>
          <wpt lat="-17.4" lon="-66.16"><name>Parada</name></wpt>`),
        'ruta.gpx',
        LINES,
      );
      expect(result.warnings).toEqual([]);
      expect(result.candidates).toEqual([
        { kind: 'line', name: 'Ida 105 (1 de 2)', coordinates: ROUTE },
        { kind: 'line', name: 'Ida 105 (2 de 2)', coordinates: second },
        { kind: 'line', name: 'Recorrido 3', coordinates: second },
        { kind: 'line', name: 'Planificada', coordinates: ROUTE },
      ]);
    });

    it('quita los puntos repetidos seguidos y omite los que no llegan a 2 puntos distintos', () => {
      const repeated = [ROUTE[0], ROUTE[0], ROUTE[1], ROUTE[1], ROUTE[2], ROUTE[0]];
      const result = parseGeoText(
        gpx(`
          <trk><name>Parado</name><trkseg>${gpxPoints('trkpt', [ROUTE[0], ROUTE[0], ROUTE[0]])}</trkseg></trk>
          <trk><name>Con pausas</name><trkseg>${gpxPoints('trkpt', repeated)}</trkseg></trk>
          <trk><name>Sin lon</name><trkseg><trkpt lat="-17.4"/><trkpt lat="-17.39" lon="-66.1"/></trkseg></trk>`),
        'ruta.gpx',
        LINES,
      );
      expect(result.candidates).toEqual([
        { kind: 'line', name: 'Con pausas', coordinates: [...ROUTE, ROUTE[0]] },
      ]);
      expect(result.warnings).toEqual([
        'Se omitió «Parado»: tiene menos de 2 puntos distintos.',
        'Se omitió «Sin lon»: sus coordenadas no son válidas.',
      ]);
    });

    it('rechaza un GPX inválido, uno sin recorridos y un GPX donde se esperan polígonos', () => {
      expect(() => parseGeoText('<gpx><trk></gpx>', 'ruta.gpx', LINES)).toThrow(
        new GeoFileError('El archivo no es un GPX válido.'),
      );
      expect(() => parseGeoText(gpx('<wpt lat="-17.4" lon="-66.1"/>'), 'ruta.gpx', LINES)).toThrow(
        new GeoFileError('El archivo no tiene recorridos.'),
      );
      expect(() => parseGeoText(gpx(''), 'zona.gpx', POLYGONS)).toThrow(
        'Use un archivo KML o GeoJSON (.kml, .geojson o .json).',
      );
      expect(() => parseGeoText('lat,lng', 'ruta.csv', LINES)).toThrow(
        'Use un archivo KML, GPX o GeoJSON (.kml, .gpx, .geojson o .json).',
      );
    });

    it('lee LineString y gx:Track de KML, también dentro de MultiGeometry', () => {
      const track = ROUTE.map(([lng, lat]) => `<gx:coord>${lng} ${lat} 2560</gx:coord>`).join('');
      const result = parseGeoText(
        `<?xml version="1.0" encoding="UTF-8"?>
<kml xmlns="http://www.opengis.net/kml/2.2" xmlns:gx="http://www.google.com/kml/ext/2.2"><Document>
  <Placemark><name>Ida</name><LineString><coordinates>${kmlCoordinates(ROUTE)}</coordinates></LineString></Placemark>
  <Placemark><name>Vuelta</name><MultiGeometry>
    ${kmlPolygon(SQUARE)}
    <gx:Track><when>2026-12-15T12:00:00Z</when>${track}</gx:Track>
    <LineString><coordinates>${kmlCoordinates([...ROUTE].reverse())}</coordinates></LineString>
  </MultiGeometry></Placemark>
</Document></kml>`,
        'rutas.kml',
        LINES,
      );
      expect(result.warnings).toEqual([]);
      expect(result.candidates).toEqual([
        { kind: 'line', name: 'Ida', coordinates: ROUTE },
        { kind: 'line', name: 'Vuelta (1 de 2)', coordinates: ROUTE },
        { kind: 'line', name: 'Vuelta (2 de 2)', coordinates: [...ROUTE].reverse() },
      ]);
    });

    it('lee LineString y MultiLineString de GeoJSON sin la altura', () => {
      const withAltitude = ROUTE.map(([lng, lat]) => [lng, lat, 2560]);
      const result = parseGeoText(
        geoJson({
          type: 'FeatureCollection',
          features: [
            {
              type: 'Feature',
              properties: { nombre: 'Ida' },
              geometry: { type: 'LineString', coordinates: withAltitude },
            },
            {
              type: 'Feature',
              properties: { name: 'Tramos' },
              geometry: { type: 'MultiLineString', coordinates: [ROUTE, withAltitude] },
            },
            {
              type: 'Feature',
              properties: {},
              geometry: { type: 'Polygon', coordinates: [SQUARE] },
            },
          ],
        }),
        'rutas.geojson',
        LINES,
      );
      expect(result.candidates.map((candidate) => [candidate.name, candidate.coordinates])).toEqual(
        [
          ['Ida', ROUTE],
          ['Tramos (1 de 2)', ROUTE],
          ['Tramos (2 de 2)', ROUTE],
        ],
      );
    });

    it('lee polígonos y recorridos a la vez si se piden los dos', () => {
      const result = parseGeoText(
        geoJson({
          type: 'GeometryCollection',
          geometries: [
            { type: 'Polygon', coordinates: [SQUARE] },
            { type: 'LineString', coordinates: ROUTE },
          ],
        }),
        'mixto.geojson',
        { kinds: ['polygon', 'line'] },
      );
      expect(result.candidates.map((candidate) => [candidate.kind, candidate.name])).toEqual([
        ['polygon', 'Polígono 1'],
        ['line', 'Recorrido 1'],
      ]);
      expect(() =>
        parseGeoText(geoJson({ type: 'Point', coordinates: [-66.1, -17.4] }), 'x.geojson', {
          kinds: ['polygon', 'line'],
        }),
      ).toThrow('El archivo no tiene polígonos ni recorridos.');
    });

    it('pide WGS84 si un recorrido viene en coordenadas proyectadas', () => {
      const projected = [
        [800000, 8075000],
        [801000, 8076000],
      ];
      expect(() =>
        parseGeoText(geoJson({ type: 'LineString', coordinates: projected }), 'r.geojson', LINES),
      ).toThrow(new GeoFileError(WGS84_MESSAGE));
      const mixed = parseGeoText(
        geoJson({ type: 'MultiLineString', coordinates: [projected, ROUTE] }),
        'r.geojson',
        LINES,
      );
      expect(mixed.candidates).toHaveLength(1);
      expect(mixed.warnings).toEqual([
        'Se omitió «Recorrido 1»: sus coordenadas no son longitud y latitud.',
        WGS84_MESSAGE,
      ]);
    });

    it('avisa si las coordenadas de un GPX parecen invertidas', () => {
      const swapped = ROUTE.map(([lng, lat]) => `<trkpt lat="${lng}" lon="${lat}"/>`).join('');
      const result = parseGeoText(gpx(`<trk><trkseg>${swapped}</trkseg></trk>`), 'ruta.gpx', LINES);
      expect(result.candidates).toHaveLength(1);
      expect(result.warnings).toEqual([SWAPPED_MESSAGE]);
    });

    it(`toma como máximo ${MAX_GEO_CANDIDATES} recorridos y avisa`, () => {
      const result = parseGeoText(
        geoJson({
          type: 'MultiLineString',
          coordinates: Array.from({ length: MAX_GEO_CANDIDATES + 1 }, () => ROUTE),
        }),
        'rutas.geojson',
        LINES,
      );
      expect(result.candidates).toHaveLength(MAX_GEO_CANDIDATES);
      expect(result.warnings).toEqual([tooManyCandidatesMessage(['line'])]);
      expect(tooManyCandidatesMessage(['line'])).toBe(
        'El archivo tiene más de 200 recorridos: se tomaron los primeros 200.',
      );
    });

    it('lee un archivo .gpx', async () => {
      const text = gpx(`<rte>${gpxPoints('rtept', ROUTE)}</rte>`);
      const result = await readGeoFile(file('ruta.gpx', text), LINES);
      expect(result.candidates[0]).toEqual({
        kind: 'line',
        name: 'Recorrido 1',
        coordinates: ROUTE,
      });
    });
  });
});
