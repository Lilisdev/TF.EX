using System.Runtime.Serialization;

namespace TF.EX.Domain.Models.WebSocket.Client
{
    // Hyperfold's lobby host controls (Lilisdev/tf-ex-matchmaking-server, hyperfold/lobby-leader).

    [DataContract]
    public class SetHostEditingMessage
    {
        [DataMember(Name = "SetHostEditing")]
        public SetHostEditing SetHostEditing { get; set; } = new SetHostEditing();
    }

    [DataContract]
    public class SetHostEditing
    {
        [DataMember(Name = "editing")]
        public bool Editing { get; set; }
    }

    [DataContract]
    public class SetSeatClosedMessage
    {
        [DataMember(Name = "SetSeatClosed")]
        public SetSeatClosed SetSeatClosed { get; set; } = new SetSeatClosed();
    }

    [DataContract]
    public class SetSeatClosed
    {
        [DataMember(Name = "seat")]
        public int Seat { get; set; }

        [DataMember(Name = "closed")]
        public bool Closed { get; set; }
    }

    [DataContract]
    public class KickSeatMessage
    {
        [DataMember(Name = "KickSeat")]
        public KickSeat KickSeat { get; set; } = new KickSeat();
    }

    [DataContract]
    public class KickSeat
    {
        [DataMember(Name = "seat")]
        public int Seat { get; set; }
    }
}
