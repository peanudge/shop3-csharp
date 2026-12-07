;;; 9장. 종합 — "앞의 기능을 모아 실제 같은 문제를 쓰면 어떤 모양이 되나?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/09-capstone.lisp
;;;       scripts/lisp/plan.sh --tree docs/dsl-examples/09-capstone.lisp   (어떤 method로 쪼갰는지 나무로)
;;;
;;; 새 기능은 없다. 주문 처리 창고:
;;;   주문 3건 (order 주문 상자 목적지)                  — 1장의 사실
;;;   !move는 거리만큼 비용, 배터리 1씩 소모             — 7장 비용, 8장 숫자
;;;   go-to는 method 셋 (대안으로 되감기 가능)           — 7장
;;;   open-order는 axiom                                — 5장
;;;   process-orders는 재귀, 끝나면 forall로 확인 후 보고 — 4장, 8장
;;;   배터리가 모자라면 충전 후 다시                      — 3장 갈래
;;; 새 방 shipping은 packing 뒤에만 이어져 있다 (거리 2).
;;;
;;; 계획을 읽을 때 볼 것 — 주문이 o2 → o1 → o3 순서로 처리된다. 왜?
;;;   1. process-orders는 axiom open-order에 묻는다. 그 답은 o3부터 나온다
;;;      (state에는 o1, o2, o3 순서로 적었지만, 변수 묶임 순서는 적은 순서와 다를 수 있다).
;;;   2. 그래서 o3부터 시도한다. 그런데 shipping까지 다녀오면 배터리가 1만 남아
;;;      다음 주문을 위해 dock으로 충전하러 갈 수 없다. 그 길은 막힌다.
;;;   3. 플래너는 되감아서 open-order의 다른 답(o2)으로 다시 시도하고, 끝까지 가는 순서를 찾는다.
;;; 바꿔 볼 것:
;;;   - 처음 배터리와 !charge 값을 6에서 8로 바꾸면 막히지 않아 o3 → o2 → o1 순서가 된다.
;;;   - go-to의 leave-shipping method를 지우면? shipping에서 나올 길이 없어도 계획이 나오는지,
;;;     어떤 순서가 되는지 보라 (o3을 마지막에 해야만 한다).

(in-package :shop-user)

(defdomain warehouse-09
  (
   ;; ---- 사실 이름 (이 domain의 어휘) ----
   ;; (robot ?r) (at ?x ?room) (hand-empty ?r) (holding ?r ?b) (battery ?r ?n)
   ;; (connected ?a ?b) (distance ?a ?b ?d) (order ?o ?b ?to) (shipped ?o)

   ;; ---- operator ----
   (:operator (!move ?r ?from ?to)
              ((at ?r ?from) (connected ?from ?to) (distance ?from ?to ?d)
               (battery ?r ?n) (call >= ?n 1)
               (assign ?n2 (call - ?n 1)))
              ((at ?r ?from) (battery ?r ?n))
              ((at ?r ?to) (battery ?r ?n2))
              ?d)

   (:operator (!charge ?r)
              ((at ?r dock) (battery ?r ?n))
              ((battery ?r ?n))
              ((battery ?r 6))
              2)

   (:operator (!pick-up ?r ?b ?room)
              ((at ?r ?room) (at ?b ?room) (hand-empty ?r))
              ((at ?b ?room) (hand-empty ?r))
              ((holding ?r ?b)))

   (:operator (!drop ?r ?b ?room)
              ((at ?r ?room) (holding ?r ?b))
              ((holding ?r ?b))
              ((at ?b ?room) (hand-empty ?r)))

   (:operator (!mark-shipped ?o)
              ()
              ()
              ((shipped ?o))
              0)

   (:operator (!report ?_msg)
              ()
              ()
              ()
              0)

   ;; ---- axiom ----
   (:- (open-order ?o ?b ?to)
       ((order ?o ?b ?to) (not (shipped ?o))))

   ;; ---- method: 이동 (대안 셋) ----
   (:method (go-to ?r ?to)
            already-there
            ((at ?r ?to))
            ())

   (:method (go-to ?r ?to)
            one-step
            ((at ?r ?from) (connected ?from ?to))
            ((!move ?r ?from ?to)))

   (:method (go-to ?r ?to)
            via-aisle
            ((at ?r ?from) (connected ?from aisle) (connected aisle ?to))
            ((!move ?r ?from aisle) (!move ?r aisle ?to)))

   (:method (go-to ?r ?to)
            via-packing                         ; packing 뒤에 있는 방(shipping): packing까지 간 뒤 한 칸
            ((connected packing ?to) (not (at ?r packing)))
            ((go-to ?r packing) (!move ?r packing ?to)))

   (:method (go-to ?r ?to)
            leave-shipping                      ; shipping에서 나오기: packing으로 한 칸 뒤 다시 go-to
            ((at ?r shipping) (not (at ?r ?to)))
            ((!move ?r shipping packing) (go-to ?r ?to)))

   ;; ---- method: 주문 하나 ----
   (:method (ship ?o)
            enough-battery
            ((order ?o ?b ?to) (robot ?r) (at ?b ?from)
             (battery ?r ?n) (call >= ?n 5))
            ((go-to ?r ?from)
             (!pick-up ?r ?b ?from)
             (go-to ?r ?to)
             (!drop ?r ?b ?to)
             (!mark-shipped ?o))
            recharge-first
            ((robot ?r))
            ((go-to ?r dock) (!charge ?r) (ship ?o)))

   ;; ---- method: 모든 주문 (재귀) ----
   (:method (process-orders)
            next
            ((open-order ?o ?_b ?_to))
            ((ship ?o) (process-orders))
            done
            ((forall (?o ?b ?to) ((order ?o ?b ?to)) ((at ?b ?to))))
            ((!report all-orders-shipped)))))

(defproblem ch09 warehouse-09
  ((robot r1) (at r1 dock) (hand-empty r1) (battery r1 6)
   (at box1 shelf-a) (at box2 shelf-b) (at box3 shelf-b)
   (order o1 box1 packing)
   (order o2 box2 packing)
   (order o3 box3 shipping)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle)
   (connected aisle packing) (connected packing aisle)
   (connected packing shipping) (connected shipping packing)
   (distance dock aisle 1) (distance aisle dock 1)
   (distance aisle shelf-a 1) (distance shelf-a aisle 1)
   (distance aisle shelf-b 1) (distance shelf-b aisle 1)
   (distance aisle packing 1) (distance packing aisle 1)
   (distance packing shipping 2) (distance shipping packing 2))
  ((process-orders)))
