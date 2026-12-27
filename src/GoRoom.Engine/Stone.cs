namespace GoRoom.Engine;

public enum Stone : byte
{
    Empty = 0,
    Black = 1,
    White = 2,
}

public static class StoneExtensions
{
    public static Stone Opponent(this Stone stone) => stone switch
    {
        Stone.Black => Stone.White,
        Stone.White => Stone.Black,
        _ => throw new ArgumentOutOfRangeException(nameof(stone), stone, "空點沒有對手顏色。"),
    };
}
