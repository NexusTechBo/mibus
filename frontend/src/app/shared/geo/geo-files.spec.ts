import {
  detectFormat,
  GeoFileError,
  MAX_GEO_CANDIDATES,
  MAX_GEO_FILE_BYTES,
  OUTSIDE_BOLIVIA_MESSAGE,
  parseGeoText,
  readGeoFile,
  SWAPPED_MESSAGE,
  TOO_MANY_CANDIDATES_MESSAGE,
  WGS84_MESSAGE,
} from './geo-files';

const POLYGONS = { kinds: ['polygon'] as const };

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
});
