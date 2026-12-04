namespace Fenix.Engine.Football

open System
open System.Numerics
open Fenix.Engine.Core

/// Builds the renderer-neutral scene for a football match snapshot. The module
/// owns geometry only: no simulation, animation or GPU resource lives here.
module MatchScene =

    let private color (r: float32) (g: float32) (b: float32) = Vector3(r, g, b)

    let private material (albedo: Vector3) (metallic: float32) (roughness: float32) : Material =
        { Albedo = albedo
          Emissive = Vector3.Zero
          Metallic = metallic
          Roughness = roughness
          NormalScale = 1f
          OcclusionStrength = 1f
          Textures = None }

    let private vertex (position: Vector3) (normal: Vector3) : Vertex =
        { Position = position
          Normal = normal
          Uv = Vector2.Zero }

    let private sceneObject (mesh: Mesh) (position: Vector3) (scale: Vector3) (material: Material) : SceneObject =
        { Mesh = mesh
          Transform =
            { Position = position
              Rotation = Quaternion.Identity
              Scale = scale }
          Material = material }

    let private rotatedObject
        (mesh: Mesh)
        (position: Vector3)
        (rotation: Quaternion)
        (scale: Vector3)
        (material: Material)
        : SceneObject =
        { Mesh = mesh
          Transform =
            { Position = position
              Rotation = rotation
              Scale = scale }
          Material = material }

    // ── Pitch palette ────────────────────────────────────────────────

    let private grassLight = color 0.140f 0.290f 0.090f
    let private grassDark = color 0.105f 0.225f 0.065f
    let private grassRunoff = color 0.065f 0.150f 0.060f
    let private pitchLine = color 0.920f 0.940f 0.890f
    let private shadowColor = color 0.028f 0.080f 0.030f
    let private white = color 0.900f 0.910f 0.880f
    let private darkMetal = color 0.045f 0.060f 0.095f
    let private boardTeal = color 0.035f 0.300f 0.300f
    let private boardBlue = color 0.025f 0.070f 0.150f
    let private boardWhite = color 0.500f 0.560f 0.570f
    let private flagYellow = color 0.850f 0.680f 0.080f
    let private ballWhite = color 0.930f 0.930f 0.900f

    let private grassMaterial light =
        material (if light then grassLight else grassDark) 0f 0.92f

    let private lineMaterial = material pitchLine 0f 0.65f
    let private whiteMaterial = material white 0f 0.55f
    let private shadowMaterial = material shadowColor 0f 1f

    // ── Lighting ─────────────────────────────────────────────────────

    let private sunDirection = Vector3.Normalize(Vector3(0.38f, 0.84f, 0.42f))

    /// Horizontal direction that shadows fall towards, opposite the sun.
    let private shadowDirection =
        - Vector3.Normalize(Vector3(sunDirection.X, 0f, sunDirection.Z))

    let private shadowRotation =
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-shadowDirection.Z, shadowDirection.X))

    // ── Flat ground geometry ─────────────────────────────────────────

    let private flatArc
        (innerRadius: float32)
        (outerRadius: float32)
        (startAngle: float32)
        (endAngle: float32)
        (segments: int)
        : Mesh =
        let segments = max 1 segments
        let vertices = ResizeArray<Vertex>()
        let indices = ResizeArray<uint32>()

        for segment in 0..segments do
            let t = float32 segment / float32 segments
            let angle = startAngle + (endAngle - startAngle) * t
            let cosAngle = MathF.Cos angle
            let sinAngle = MathF.Sin angle

            vertices.Add(vertex (Vector3(cosAngle * innerRadius, 0f, sinAngle * innerRadius)) Vector3.UnitY)
            vertices.Add(vertex (Vector3(cosAngle * outerRadius, 0f, sinAngle * outerRadius)) Vector3.UnitY)

        for segment in 0 .. segments - 1 do
            let inner = uint32 (segment * 2)
            let outer = inner + 1u
            let nextInner = inner + 2u
            let nextOuter = inner + 3u

            // Counter-clockwise seen from above, so the +Y normal is front-facing.
            indices.Add inner
            indices.Add nextInner
            indices.Add nextOuter
            indices.Add inner
            indices.Add nextOuter
            indices.Add outer

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          BoundsRadius = outerRadius }

    let private flatDisc (radius: float32) (segments: int) : Mesh =
        let segments = max 3 segments
        let vertices = ResizeArray<Vertex>()
        let indices = ResizeArray<uint32>()
        vertices.Add(vertex Vector3.Zero Vector3.UnitY)

        for segment in 0 .. segments - 1 do
            let angle = MathF.PI * 2f * float32 segment / float32 segments
            vertices.Add(vertex (Vector3(MathF.Cos angle * radius, 0f, MathF.Sin angle * radius)) Vector3.UnitY)

        for segment in 0 .. segments - 1 do
            let current = 1u + uint32 segment
            let next = 1u + uint32 ((segment + 1) % segments)
            indices.Add 0u
            indices.Add next
            indices.Add current

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          BoundsRadius = radius }

    let private blobShadowMesh = flatDisc 1f 24

    /// Soft contact shadow stretched away from the light. Geometry shadows and a
    /// proper shadow pass can replace it once the renderer supports them.
    let private addBlobShadow
        (objects: ResizeArray<SceneObject>)
        (position: Vector3)
        (length: float32)
        (width: float32)
        (offset: float32)
        =
        let center = position + shadowDirection * offset

        objects.Add(
            rotatedObject
                blobShadowMesh
                (Vector3(center.X, 0.016f, center.Z))
                shadowRotation
                (Vector3(length * 0.5f, 1f, width * 0.5f))
                shadowMaterial
        )

    let private addArc
        (objects: ResizeArray<SceneObject>)
        (x: float32)
        (z: float32)
        (innerRadius: float32)
        (outerRadius: float32)
        (startAngle: float32)
        (endAngle: float32)
        (segments: int)
        : unit =
        objects.Add(
            sceneObject
                (flatArc innerRadius outerRadius startAngle endAngle segments)
                (Vector3(x, 0.023f, z))
                Vector3.One
                lineMaterial
        )

    let private addLineX (objects: ResizeArray<SceneObject>) (x0: float32) (x1: float32) (z: float32) =
        let length = abs (x1 - x0)

        if length > 0f then
            objects.Add(
                sceneObject
                    Meshes.cube
                    (Vector3((x0 + x1) * 0.5f, 0.011f, z))
                    (Vector3(length, 0.022f, 0.14f))
                    lineMaterial
            )

    let private addLineZ (objects: ResizeArray<SceneObject>) (x: float32) (z0: float32) (z1: float32) =
        let length = abs (z1 - z0)

        if length > 0f then
            objects.Add(
                sceneObject
                    Meshes.cube
                    (Vector3(x, 0.011f, (z0 + z1) * 0.5f))
                    (Vector3(0.14f, 0.022f, length))
                    lineMaterial
            )

    let private addMarkings (objects: ResizeArray<SceneObject>) (pitch: Pitch) =
        let halfLength = pitch.Length * 0.5f
        let halfWidth = pitch.Width * 0.5f
        let lineHalfWidth = 0.07f
        let circleRadius = 9.15f
        let penaltyDepth = 16.5f
        let penaltyHalfWidth = 20.16f
        let goalAreaDepth = 5.5f
        let goalAreaHalfWidth = 9.16f
        let spotRadius = 0.13f
        let spotMesh = flatDisc spotRadius 24
        let arcHalfAngle = MathF.Acos((penaltyDepth - 11f) / circleRadius)

        let boundaryX = halfLength - lineHalfWidth
        let boundaryZ = halfWidth - lineHalfWidth

        addLineX objects -boundaryX boundaryX boundaryZ
        addLineX objects -boundaryX boundaryX -boundaryZ
        addLineZ objects -boundaryX -boundaryZ boundaryZ
        addLineZ objects boundaryX -boundaryZ boundaryZ
        addLineZ objects 0f -boundaryZ boundaryZ

        addArc objects 0f 0f (circleRadius - lineHalfWidth) (circleRadius + lineHalfWidth) 0f (MathF.PI * 2f) 96

        objects.Add(sceneObject spotMesh (Vector3(0f, 0.024f, 0f)) Vector3.One lineMaterial)

        for side in [ -1f; 1f ] do
            let goalLineX = side * boundaryX
            let penaltyFrontX = side * (halfLength - penaltyDepth)
            let goalAreaFrontX = side * (halfLength - goalAreaDepth)
            let spotX = side * (halfLength - 11f)

            addLineX objects goalLineX penaltyFrontX penaltyHalfWidth
            addLineX objects goalLineX penaltyFrontX -penaltyHalfWidth
            addLineZ objects penaltyFrontX -penaltyHalfWidth penaltyHalfWidth

            addLineX objects goalLineX goalAreaFrontX goalAreaHalfWidth
            addLineX objects goalLineX goalAreaFrontX -goalAreaHalfWidth
            addLineZ objects goalAreaFrontX -goalAreaHalfWidth goalAreaHalfWidth

            objects.Add(sceneObject spotMesh (Vector3(spotX, 0.024f, 0f)) Vector3.One lineMaterial)

            if side < 0f then
                addArc
                    objects
                    spotX
                    0f
                    (circleRadius - lineHalfWidth)
                    (circleRadius + lineHalfWidth)
                    -arcHalfAngle
                    arcHalfAngle
                    48
            else
                addArc
                    objects
                    spotX
                    0f
                    (circleRadius - lineHalfWidth)
                    (circleRadius + lineHalfWidth)
                    (MathF.PI - arcHalfAngle)
                    (MathF.PI + arcHalfAngle)
                    48

        // Corner quadrants.
        addArc objects -boundaryX -boundaryZ 0.86f 1.14f 0f (MathF.PI * 0.5f) 12
        addArc objects -boundaryX boundaryZ 0.86f 1.14f (-MathF.PI * 0.5f) 0f 12
        addArc objects boundaryX -boundaryZ 0.86f 1.14f (MathF.PI * 0.5f) MathF.PI 12
        addArc objects boundaryX boundaryZ 0.86f 1.14f MathF.PI (MathF.PI * 1.5f) 12

    // ── Perimeter and stadium ────────────────────────────────────────

    /// Paved concourse around the pitch. It keeps the eye on the field and gives
    /// the bowl a base instead of an endless field of grass runoff.
    let private addConcourse (objects: ResizeArray<SceneObject>) (pitch: Pitch) =
        let innerHalfLength = pitch.Length * 0.5f + 6f
        let innerHalfWidth = pitch.Width * 0.5f + 6f
        let extent = 170f
        let y = -0.02f
        let thickness = 0.04f
        let paved = material (color 0.055f 0.070f 0.085f) 0f 0.96f

        for side in [ -1f; 1f ] do
            objects.Add(
                sceneObject
                    Meshes.cube
                    (Vector3(0f, y, side * (innerHalfWidth + extent) * 0.5f))
                    (Vector3(extent * 2f, thickness, extent - innerHalfWidth))
                    paved
            )

        for side in [ -1f; 1f ] do
            objects.Add(
                sceneObject
                    Meshes.cube
                    (Vector3(side * (innerHalfLength + extent) * 0.5f, y, 0f))
                    (Vector3(extent - innerHalfLength, thickness, innerHalfWidth * 2f))
                    paved
            )

    let private addAdvertisingBoards (objects: ResizeArray<SceneObject>) (pitch: Pitch) =
        let halfLength = pitch.Length * 0.5f
        let halfWidth = pitch.Width * 0.5f
        let sideZ = halfWidth + 3.2f
        let endX = halfLength + 3.2f
        let segmentLength = 10.5f
        let boardHeight = 0.95f

        let boardColor index =
            match index % 5 with
            | 0 -> boardTeal
            | 1 -> boardBlue
            | 2 -> boardWhite
            | _ -> boardBlue

        for side in [ -1f; 1f ] do
            for index in 0..9 do
                let x = -halfLength + (float32 index + 0.5f) * segmentLength

                objects.Add(
                    sceneObject
                        Meshes.cube
                        (Vector3(x, boardHeight * 0.5f, side * sideZ))
                        (Vector3(segmentLength - 0.25f, boardHeight, 0.18f))
                        (material (boardColor index) 0f 0.55f)
                )

        for side in [ -1f; 1f ] do
            for index in 0..5 do
                let z = -halfWidth + (float32 index + 0.5f) * (pitch.Width / 6f)

                objects.Add(
                    sceneObject
                        Meshes.cube
                        (Vector3(side * endX, boardHeight * 0.5f, z))
                        (Vector3(0.18f, boardHeight, pitch.Width / 6f - 0.25f))
                        (material (boardColor (index + 2)) 0f 0.55f)
                )

    let private addStands (objects: ResizeArray<SceneObject>) =
        let seatTones =
            [| material (color 0.115f 0.135f 0.175f) 0f 0.92f
               material (color 0.150f 0.170f 0.215f) 0f 0.92f
               material (color 0.085f 0.100f 0.140f) 0f 0.94f
               material (color 0.180f 0.195f 0.240f) 0f 0.92f |]

        let concrete = material (color 0.100f 0.115f 0.145f) 0f 0.95f
        let rowCount = 5
        let rowDepth = 1.7f
        let rowHeight = 0.9f
        let sectionCount = 4

        let addTerraces (origin: Vector3) (lengthAxis: Vector3) (outward: Vector3) (length: float32) =
            let sectionLength = length / float32 sectionCount

            for row in 0 .. rowCount - 1 do
                let height = rowHeight * float32 (row + 1)
                let depthOffset = rowDepth * (float32 row + 0.5f)

                for section in 0 .. sectionCount - 1 do
                    let along = -length * 0.5f + sectionLength * (float32 section + 0.5f)
                    let center = origin + outward * depthOffset + lengthAxis * along
                    let seatMaterial = seatTones[(row + section) % seatTones.Length]

                    let scale =
                        if abs lengthAxis.X > 0.5f then
                            Vector3(sectionLength - 0.25f, height, rowDepth - 0.15f)
                        else
                            Vector3(rowDepth - 0.15f, height, sectionLength - 0.25f)

                    objects.Add(sceneObject Meshes.cube center scale seatMaterial)

        for side in [ -1f; 1f ] do
            addTerraces (Vector3(0f, 0f, side * 43.5f)) Vector3.UnitX (Vector3(0f, 0f, side)) 200f

            objects.Add(sceneObject Meshes.cube (Vector3(0f, 3.2f, side * 54.5f)) (Vector3(200f, 6.4f, 1.2f)) concrete)

        // Behind the goals only a low perimeter wall is needed: the broadcast
        // camera sits near the south touchline, so end stands would sit between
        // the camera and the pitch.
        for side in [ -1f; 1f ] do
            objects.Add(sceneObject Meshes.cube (Vector3(side * 58.5f, 1.25f, 0f)) (Vector3(0.6f, 2.5f, 80f)) concrete)

    // ── Goals and flags ──────────────────────────────────────────────

    let private addGoal (objects: ResizeArray<SceneObject>) (pitch: Pitch) (side: float32) =
        let goalX = side * (pitch.Length * 0.5f)
        let backX = goalX + side * 1.9f
        let postRadius = 0.07f
        let goalHeight = 2.44f
        let goalHalfWidth = 3.66f
        let postMesh = Meshes.cylinder 12

        let crossbarRotation =
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f)

        for z in [ -goalHalfWidth; goalHalfWidth ] do
            objects.Add(
                sceneObject
                    postMesh
                    (Vector3(goalX, goalHeight * 0.5f, z))
                    (Vector3(postRadius, goalHeight, postRadius))
                    whiteMaterial
            )

            objects.Add(
                sceneObject
                    postMesh
                    (Vector3(backX, goalHeight * 0.5f, z))
                    (Vector3(postRadius, goalHeight, postRadius))
                    whiteMaterial
            )

            objects.Add(
                rotatedObject
                    postMesh
                    (Vector3((goalX + backX) * 0.5f, goalHeight, z))
                    crossbarRotation
                    (Vector3(postRadius, abs (backX - goalX), postRadius))
                    whiteMaterial
            )

        objects.Add(
            rotatedObject
                postMesh
                (Vector3(goalX, goalHeight, 0f))
                crossbarRotation
                (Vector3(postRadius, goalHalfWidth * 2f, postRadius))
                whiteMaterial
        )

        objects.Add(
            sceneObject
                Meshes.cube
                (Vector3(backX, 0.05f, 0f))
                (Vector3(postRadius, 0.10f, goalHalfWidth * 2f))
                whiteMaterial
        )

    let private addCornerFlags (objects: ResizeArray<SceneObject>) (pitch: Pitch) =
        let halfLength = pitch.Length * 0.5f
        let halfWidth = pitch.Width * 0.5f
        let poleMesh = Meshes.cylinder 8
        let poleHeight = 1.55f

        for x in [ -halfLength; halfLength ] do
            for z in [ -halfWidth; halfWidth ] do
                objects.Add(
                    sceneObject
                        poleMesh
                        (Vector3(x, poleHeight * 0.5f, z))
                        (Vector3(0.025f, poleHeight, 0.025f))
                        whiteMaterial
                )

                let flagX = if x < 0f then x + 0.20f else x - 0.20f

                objects.Add(
                    sceneObject
                        Meshes.cube
                        (Vector3(flagX, poleHeight - 0.18f, z))
                        (Vector3(0.40f, 0.24f, 0.015f))
                        (material flagYellow 0f 0.60f)
                )

    // ── Players and ball ─────────────────────────────────────────────

    let private skinTones =
        [| color 0.78f 0.56f 0.40f
           color 0.62f 0.42f 0.28f
           color 0.43f 0.28f 0.19f
           color 0.88f 0.70f 0.55f |]

    let private hairColor = color 0.055f 0.040f 0.030f

    let private addPlayer
        (objects: ResizeArray<SceneObject>)
        (position: Vector3)
        (kit: Kit)
        (number: int)
        (facing: float32)
        =
        let legMesh = Meshes.cylinder 10
        let bodyMesh = Meshes.cylinder 16
        let armMesh = Meshes.cylinder 8
        let headMesh = Meshes.sphere 16 10
        let skin = skinTones[abs number % skinTones.Length]
        let skinMaterial = material skin 0f 0.70f
        let hairMaterial = material hairColor 0f 0.85f
        let shirtMaterial = material kit.Shirt 0f 0.56f
        let shortsMaterial = material kit.Shorts 0f 0.62f
        let socksMaterial = material kit.Socks 0f 0.78f
        let bootMaterial = material (color 0.018f 0.018f 0.020f) 0f 0.38f
        let x = position.X
        let z = position.Z
        let yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -facing)
        let forward = Vector3(MathF.Cos facing, 0f, MathF.Sin facing)

        addBlobShadow objects position 0.72f 0.42f 0.20f

        for legZ in [ -0.105f; 0.105f ] do
            let bootPosition = Vector3(x, 0.035f, z + legZ) + forward * 0.035f

            objects.Add(rotatedObject Meshes.cube bootPosition yaw (Vector3(0.24f, 0.07f, 0.12f)) bootMaterial)

            objects.Add(
                sceneObject legMesh (Vector3(x, 0.445f, z + legZ)) (Vector3(0.074f, 0.75f, 0.074f)) socksMaterial
            )

        objects.Add(sceneObject bodyMesh (Vector3(x, 0.92f, z)) (Vector3(0.18f, 0.24f, 0.18f)) shortsMaterial)
        objects.Add(sceneObject bodyMesh (Vector3(x, 1.29f, z)) (Vector3(0.20f, 0.50f, 0.20f)) shirtMaterial)

        for armZ, tilt in [ -0.235f, -0.10f; 0.235f, 0.10f ] do
            let armOffset = Vector3.Transform(Vector3(0f, 0f, armZ), yaw)

            objects.Add(
                rotatedObject
                    armMesh
                    (Vector3(x, 1.27f, z) + armOffset)
                    (Quaternion.CreateFromAxisAngle(forward, tilt))
                    (Vector3(0.048f, 0.48f, 0.048f))
                    shirtMaterial
            )

        objects.Add(sceneObject headMesh (Vector3(x, 1.66f, z)) (Vector3(0.13f, 0.13f, 0.13f)) skinMaterial)

        objects.Add(sceneObject headMesh (Vector3(x, 1.735f, z)) (Vector3(0.133f, 0.060f, 0.133f)) hairMaterial)

    let private addBall (objects: ResizeArray<SceneObject>) (ball: Ball) =
        let ballMesh = Meshes.sphere 16 10
        let position = ball.Position
        let radius = max 0.02f ball.Radius

        addBlobShadow objects position (radius * 2.2f) (radius * 1.7f) (radius * 0.8f)

        objects.Add(
            sceneObject
                ballMesh
                (Vector3(position.X, radius, position.Z))
                (Vector3(radius, radius, radius))
                (material ballWhite 0f 0.42f)
        )

    let private addSide (objects: ResizeArray<SceneObject>) (side: MatchSide) =
        for pose in side.Poses do
            let kit =
                if pose.Player.Role = Role.Goalkeeper then
                    side.Team.GoalkeeperKit
                else
                    side.Team.Kit

            addPlayer objects pose.Position kit pose.Player.Number pose.Facing

    /// Broadcast-style camera that keeps both goals and every player in view at
    /// 16:9. The near corners sit just outside the frame, like a match broadcast.
    let camera (_pitch: Pitch) : Camera =
        { Position = Vector3(0f, 42f, 68f)
          Target = Vector3(0f, 0f, 0f)
          Up = Vector3.UnitY
          FieldOfView = MathF.PI * 0.255f
          NearPlane = 0.5f
          FarPlane = 600f }

    let create (matchState: FootballMatch) : Scene =
        let pitch = matchState.Pitch
        let objects = ResizeArray<SceneObject>()
        let halfLength = pitch.Length * 0.5f
        let halfWidth = pitch.Width * 0.5f
        let stripeCount = 14
        let stripeLength = pitch.Length / float32 stripeCount
        let runoffMesh = Meshes.plane 170f

        objects.Add(sceneObject runoffMesh (Vector3(0f, -0.055f, 0f)) Vector3.One (material grassRunoff 0f 1f))

        for stripe in 0 .. stripeCount - 1 do
            let x = -halfLength + (float32 stripe + 0.5f) * stripeLength

            objects.Add(
                sceneObject
                    Meshes.cube
                    (Vector3(x, -0.01f, 0f))
                    (Vector3(stripeLength, 0.02f, pitch.Width))
                    (grassMaterial (stripe % 2 = 0))
            )

        addMarkings objects pitch
        addConcourse objects pitch
        addAdvertisingBoards objects pitch
        addStands objects
        addGoal objects pitch -1f
        addGoal objects pitch 1f
        addCornerFlags objects pitch
        addSide objects matchState.Home
        addSide objects matchState.Away
        addBall objects matchState.Ball

        { Scene.Empty with
            Camera = camera pitch
            Objects = objects.ToArray()
            Grid = None
            Fog =
                { Start = 110f
                  End = 420f
                  Strength = 0.35f }
            Ambient = 0.54f
            SunDirection = sunDirection
            SunColor = Vector3(1.0f, 0.95f, 0.84f)
            SkyColor = color 0.030f 0.085f 0.170f
            HorizonColor = color 0.360f 0.500f 0.610f }
