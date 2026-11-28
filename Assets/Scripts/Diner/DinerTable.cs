using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// One diner table. Customers are spawned by DinerManager and assigned here;
/// the player presses E while looking at the table. The selected hotbar dish
/// serves one customer, or a selected ServingTray serves every matching dish
/// it carries. Wrong dishes are left in the player's inventory.
///
/// Add this to an Interactable table root (a RequireComponent adds the
/// Interactable), then drag up to four seat empties into Seats. If Seats is
/// empty the component creates four local seat points around the table.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class DinerTable : MonoBehaviour
{
    [Tooltip("Seat positions for this table, up to four. Empty entries are ignored. If none are assigned, four seats are generated around the table.")]
    [SerializeField] private Transform[] seats;

    [Tooltip("Radius used for generated seats when no seat transforms are assigned.")]
    [SerializeField, Min(0.5f)] private float generatedSeatRadius = 1.7f;

    private readonly List<Customer> customers = new List<Customer>();
    private readonly List<DinerOrder> orders = new List<DinerOrder>();

    private DinerManager manager;
    private Interactable interactable;
    private float feedbackUntil;
    private string savedPrompt = string.Empty;
    private bool tableCompletionReported;

    /// <summary>True until every customer in the group has been served and left.</summary>
    public bool IsOccupied { get { return PendingOrderCount > 0 || customers.Count > 0; } }

    /// <summary>Orders at this table, including served ones shown in green
    /// until the table is reassigned.</summary>
    public IReadOnlyList<DinerOrder> Orders { get { return orders; } }

    /// <summary>Orders that still need food.</summary>
    public int PendingOrderCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < orders.Count; i++)
            {
                if (orders[i] != null && !orders[i].Served) count++;
            }
            return count;
        }
    }

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        if (interactable == null) interactable = gameObject.AddComponent<Interactable>();

        interactable.Carryable = false;
        interactable.Interacted += OnInteracted;

        if (manager == null) manager = FindAnyObjectByType<DinerManager>();
        EnsureSeats();
        RefreshPrompt();
    }

    private void OnDestroy()
    {
        if (interactable != null) interactable.Interacted -= OnInteracted;

        for (int i = 0; i < customers.Count; i++)
        {
            if (customers[i] != null) customers[i].Left -= OnCustomerLeft;
        }
    }

    private void Update()
    {
        if (feedbackUntil > 0f && Time.time >= feedbackUntil)
        {
            feedbackUntil = 0f;
            RefreshPrompt();
        }
    }

    /// <summary>Returns the seat transform for customer index, or a generated
    /// point around the table if there is no assigned seat for that index.</summary>
    public Transform GetSeat(int index)
    {
        EnsureSeats();
        if (seats != null && index >= 0 && index < seats.Length && seats[index] != null)
        {
            return seats[index];
        }

        // Keeps spawning working even if the Inspector has too few seat points.
        GameObject point = new GameObject("GeneratedSeat " + (index + 1));
        point.transform.SetParent(transform, false);

        float angle = (360f / 4f) * index * Mathf.Deg2Rad;
        point.transform.localPosition = new Vector3(
            Mathf.Cos(angle) * generatedSeatRadius,
            0f,
            Mathf.Sin(angle) * generatedSeatRadius);
        point.transform.localRotation = Quaternion.LookRotation(-point.transform.localPosition);

        if (seats == null) seats = new Transform[4];
        if (index >= seats.Length)
        {
            Transform[] expanded = new Transform[index + 1];
            Array.Copy(seats, expanded, seats.Length);
            seats = expanded;
        }
        seats[index] = point.transform;
        return point.transform;
    }

    /// <summary>Called by DinerManager after it has spawned a group.</summary>
    public void AssignGroup(List<Customer> newCustomers, List<DinerOrder> newOrders)
    {
        for (int i = 0; i < customers.Count; i++)
        {
            if (customers[i] != null) customers[i].Left -= OnCustomerLeft;
        }

        customers.Clear();
        orders.Clear();
        tableCompletionReported = false;

        if (newCustomers != null)
        {
            for (int i = 0; i < newCustomers.Count; i++)
            {
                if (newCustomers[i] == null) continue;
                newCustomers[i].Left -= OnCustomerLeft;
                newCustomers[i].Left += OnCustomerLeft;
            }
            customers.AddRange(newCustomers);
        }
        if (newOrders != null) orders.AddRange(newOrders);

        RefreshPrompt();
    }

    /// <summary>Called by a served customer when it has walked back out.</summary>
    public void NotifyCustomerLeft(Customer customer)
    {
        if (customer == null) return;
        customer.Left -= OnCustomerLeft;
        customers.Remove(customer);
        TryReportTableCompleted();
        if (PendingOrderCount == 0 && customers.Count == 0) RefreshPrompt();
    }

    private void OnCustomerLeft(Customer customer)
    {
        NotifyCustomerLeft(customer);
    }

    private void OnInteracted(GameObject player)
    {
        if (manager == null) manager = FindAnyObjectByType<DinerManager>();
        if (manager == null) return;

        if (PendingOrderCount == 0)
        {
            ShowFeedback("No orders at this table");
            return;
        }

        PlayerInventory inventory = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (inventory == null || inventory.SelectedItem == null)
        {
            ShowFeedback("Select a dish first");
            return;
        }

        ServingTray tray = inventory.SelectedItem.GetComponent<ServingTray>();
        if (tray != null)
        {
            ServeFromTray(tray);
            return;
        }

        DinerManager.DishEntry dish = manager.FindDish(inventory.SelectedItem.name);
        if (dish == null)
        {
            ShowFeedback("That is not a menu dish");
            return;
        }

        int orderIndex = -1;
        for (int i = 0; i < orders.Count; i++)
        {
            DinerOrder currentOrder = orders[i];
            if (currentOrder == null || currentOrder.Served) continue;
            if (string.Equals(currentOrder.DishName, dish.displayName, StringComparison.OrdinalIgnoreCase))
            {
                orderIndex = i;
                break;
            }
        }

        if (orderIndex < 0)
        {
            ShowFeedback("Wrong dish - needs " + OrderNames());
            return;
        }

        inventory.DestroySelected();

        // Keep the order in the list, but mark it served so the HUD can show it
        // in green until this table is reassigned to a new group.
        DinerOrder order = orders[orderIndex];
        order.Served = true;
        if (order.Customer != null)
        {
            order.Customer.MarkServed();
        }

        manager.RegisterServed();
        TryReportTableCompleted();
        ShowFeedback("Served " + dish.displayName + "!");
    }

    /// <summary>Serves every tray dish that matches a pending order. Dishes
    /// with no matching order stay on the tray for the next table.</summary>
    private void ServeFromTray(ServingTray tray)
    {
        List<DinerOrder> availableOrders = new List<DinerOrder>();
        for (int i = 0; i < orders.Count; i++)
        {
            if (orders[i] != null && !orders[i].Served) availableOrders.Add(orders[i]);
        }

        List<int> trayIndices = new List<int>();
        List<DinerOrder> ordersToServe = new List<DinerOrder>();
        IReadOnlyList<string> trayDishes = tray.Dishes;

        for (int t = 0; t < trayDishes.Count; t++)
        {
            DinerManager.DishEntry dish = manager.FindDish(trayDishes[t]);
            if (dish == null) continue;

            for (int o = 0; o < availableOrders.Count; o++)
            {
                DinerOrder order = availableOrders[o];
                if (!string.Equals(order.DishName, dish.displayName, StringComparison.OrdinalIgnoreCase)) continue;

                trayIndices.Add(t);
                ordersToServe.Add(order);
                availableOrders.RemoveAt(o);
                break;
            }
        }

        if (ordersToServe.Count == 0)
        {
            ShowFeedback("Wrong dishes - needs " + OrderNames());
            return;
        }

        for (int i = 0; i < ordersToServe.Count; i++)
        {
            DinerOrder order = ordersToServe[i];
            order.Served = true;
            if (order.Customer != null) order.Customer.MarkServed();
            manager.RegisterServed();
        }

        tray.RemoveDishes(trayIndices);
        TryReportTableCompleted();
        ShowFeedback("Served " + ordersToServe.Count + (ordersToServe.Count == 1 ? " dish!" : " dishes!"));
    }

    /// <summary>Counts this table group once, as soon as every order is served.
    /// Served orders stay in the list for the HUD, so PendingOrderCount is the
    /// reliable "all done" check.</summary>
    private void TryReportTableCompleted()
    {
        if (tableCompletionReported || orders.Count == 0 || PendingOrderCount > 0) return;

        tableCompletionReported = true;
        if (manager == null) manager = FindAnyObjectByType<DinerManager>();
        if (manager != null) manager.RegisterTableCompleted(this);
    }

    private void EnsureSeats()
    {
        if (seats != null && seats.Length > 0) return;
        seats = new Transform[4];
        for (int i = 0; i < seats.Length; i++) GetSeat(i);
    }

    private void RefreshPrompt()
    {
        if (interactable == null) return;

        if (PendingOrderCount == 0)
        {
            interactable.Prompt = string.Empty;
            savedPrompt = string.Empty;
            return;
        }

        savedPrompt = "Serve: " + OrderNames();
        if (feedbackUntil <= 0f) interactable.Prompt = savedPrompt;
    }

    private void ShowFeedback(string message)
    {
        if (interactable == null) return;
        interactable.Prompt = message;
        feedbackUntil = Time.time + 1.8f;
    }

    /// <summary>Names of orders that still need food; served green lines are
    /// kept in the HUD but are no longer part of the prompt.</summary>
    private string OrderNames()
    {
        if (PendingOrderCount == 0) return string.Empty;

        string result = string.Empty;
        for (int i = 0; i < orders.Count; i++)
        {
            DinerOrder order = orders[i];
            if (order == null || order.Served) continue;
            if (result.Length > 0) result += ", ";
            result += order.DishName;
        }
        return result;
    }
}

/// <summary>One customer's order at a table. Served orders stay in the list
/// until the table is reassigned so the HUD can show them in green.</summary>
[Serializable]
public sealed class DinerOrder
{
    public string DishName;
    public Customer Customer;
    public bool Served;

    public DinerOrder(string dishName)
        : this(dishName, null)
    {
    }

    public DinerOrder(string dishName, Customer customer)
    {
        DishName = dishName;
        Customer = customer;
        Served = false;
    }
}
