#!/bin/bash
# Start both the .NET API and React dev server.
# Press Ctrl+C once to stop everything.

trap 'kill 0' EXIT

echo "=== Starting .NET API on http://localhost:5000 ==="
dotnet watch --project src/MeshDemo.Api -- --urls http://localhost:5000 &

echo "=== Starting React dev server ==="
cd client && npm run dev &

wait
