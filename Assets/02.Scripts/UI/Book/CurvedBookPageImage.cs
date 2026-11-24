using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 곡면 종이: 원통으로 휜 종이를 캔버스 좌표로 투영해 그린다. 앞면·뒷면 두 그래픽이 같은 곡면을 나눠 쓰고, 각자 보이는 면만 그린다.
/// MQ-bit/2d-team-portfolio(PotionInformation)의 CurvedBookPageImage를 옮겨 와, 가로줄(행)마다 진행도를 따로 갖게 바꿨다:
/// 아래쪽 줄이 먼저 들리고 위쪽 줄은 spread만큼 늦게 따라와서, 종이가 아래 모서리부터 벗겨지듯 비스듬히 넘어간다.
/// 위치는 넘김 층(UI_BookPageTurn의 TurnLayer) 좌표로 직접 만든다 (경첩 위치와 종이 크기도 줄마다 진행도로 보간). 책 넘김 효과가 쓴다.
/// </summary>
public sealed class CurvedBookPageImage : RawImage
{
    private const int Columns = 48;
    private const int Rows = 24;
    private float _progress;
    private float _curl = 1.4f;
    private float _perspective = 0.14f;
    private float _spread;
    private bool _forward = true;
    private bool _backFace;
    private Vector2 _hingeFrom;
    private Vector2 _hingeTo;
    private Vector2 _sizeFrom = Vector2.one;
    private Vector2 _sizeTo = Vector2.one;

    /// <param name="spread">0이면 모든 줄이 함께 넘어가고, 클수록 위쪽 줄이 더 늦게 시작한다 (0.6이면 위 끝이 진행 36%쯤에 움직이기 시작).</param>
    public void Configure(float progress, float curl, float perspective, bool forward, bool backFace,
        float spread, Vector2 hingeFrom, Vector2 hingeTo, Vector2 sizeFrom, Vector2 sizeTo)
    {
        _progress = Mathf.Clamp01(progress);
        _curl = curl;
        _perspective = perspective;
        _forward = forward;
        _backFace = backFace;
        _spread = Mathf.Max(0f, spread);
        _hingeFrom = hingeFrom;
        _hingeTo = hingeTo;
        _sizeFrom = sizeFrom;
        _sizeTo = sizeTo;
        SetVerticesDirty();
    }

    public void CopySurfaceFrom(CurvedBookPageImage source)
    {
        Configure(source._progress, source._curl, source._perspective, source._forward, source._backFace,
            source._spread, source._hingeFrom, source._hingeTo, source._sizeFrom, source._sizeTo);
    }

    /// <summary>높이 v(0 아래 ~ 1 위)에 있는 줄의 진행도. 아래쪽이 먼저 앞서고 위쪽은 spread만큼 늦다.</summary>
    public float RowProgress(float v)
    {
        return Mathf.Clamp01(_progress * (1f + _spread) - _spread * v);
    }

    /// <summary>높이 v의 줄에서 종이 가로 위치 s(0 경첩 ~ 1 바깥 끝)가 있는 곳 (넘김 층 좌표).</summary>
    public Vector2 Project(float s, float v)
    {
        float p = RowProgress(v);
        float bend = Bend(p);
        float start = Angle(0f, p);
        float angle = Angle(s, p);
        float x;
        float lift;
        if (Mathf.Abs(bend) < 0.0001f)
        {
            x = s * Mathf.Cos(start);
            lift = s * Mathf.Sin(start);
        }
        else
        {
            x = (Mathf.Sin(start) - Mathf.Sin(angle)) / bend;
            lift = (Mathf.Cos(angle) - Mathf.Cos(start)) / bend;
        }

        float projection = 1f / (1f - lift * _perspective);
        var size = Vector2.Lerp(_sizeFrom, _sizeTo, p);
        var hinge = Vector2.Lerp(_hingeFrom, _hingeTo, p);
        return hinge + new Vector2((_forward ? 1f : -1f) * x * size.x * projection,
            ((v - 0.5f) * size.y + lift * size.x * 0.045f) * projection);
    }

    private float Bend(float p)
    {
        return _curl * Mathf.Sin(p * Mathf.PI);
    }

    private float Angle(float s, float p)
    {
        return p * Mathf.PI + Bend(p) * (0.5f - s);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        for (int row = 0; row < Rows; row++)
        {
            float bottom = row / (float)Rows;
            float top = (row + 1) / (float)Rows;
            float p = RowProgress((bottom + top) * 0.5f);
            float bend = Bend(p);
            float fold = Mathf.Abs(bend) > 0.0001f ? (Angle(0f, p) - Mathf.PI * 0.5f) / bend : -1f;
            for (int column = 0; column < Columns; column++)
            {
                float from = column / (float)Columns;
                float to = (column + 1) / (float)Columns;
                // 접힌 곳에서 정확히 나눠 앞뒷면이 틈 없이 만나게 한다 (줄마다 접히는 곳이 다르다)
                if (fold > from && fold < to)
                {
                    AddQuad(mesh, from, fold, bottom, top, p);
                    AddQuad(mesh, fold, to, bottom, top, p);
                }
                else
                {
                    AddQuad(mesh, from, to, bottom, top, p);
                }
            }
        }
    }

    private void AddQuad(VertexHelper mesh, float from, float to, float bottom, float top, float rowProgress)
    {
        bool facesBack = Mathf.Cos(Angle((from + to) * 0.5f, rowProgress)) < 0f;
        if (facesBack != _backFace)
        {
            return;
        }

        int first = mesh.currentVertCount;
        AddVertex(mesh, from, bottom);
        AddVertex(mesh, from, top);
        AddVertex(mesh, to, top);
        AddVertex(mesh, to, bottom);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first + 2, first + 3, first);
    }

    private void AddVertex(VertexHelper mesh, float s, float v)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.position = Project(s, v);
        float shade = Mathf.Lerp(0.64f, 1f, Mathf.Abs(Mathf.Cos(Angle(s, RowProgress(v)))));
        vertex.color = new Color(color.r * shade, color.g * shade, color.b * shade, color.a);
        float u = _forward != _backFace ? s : 1f - s;
        vertex.uv0 = new Vector2(uvRect.x + u * uvRect.width, uvRect.y + v * uvRect.height);
        mesh.AddVert(vertex);
    }
}
